using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class RuntimeMetrics
{
    private long requests,errors,elapsed;
    private readonly DateTime started=DateTime.UtcNow;
    public void Record(int status,long ms){Interlocked.Increment(ref requests);Interlocked.Add(ref elapsed,ms);if(status>=500)Interlocked.Increment(ref errors);}
    public object Snapshot(){
        var n=Interlocked.Read(ref requests);
        return new{uptimeSeconds=(long)(DateTime.UtcNow-started).TotalSeconds,requests=n,serverErrors=Interlocked.Read(ref errors),averageMs=n==0?0:Math.Round((double)Interlocked.Read(ref elapsed)/n,1)};
    }
}
public sealed class SecurityAuditMiddleware(RequestDelegate next,ILogger<SecurityAuditMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx,RuntimeMetrics metrics,SecurityDb db){
        var route=(ctx.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText??"";
        var api=ctx.Request.Path.StartsWithSegments("/api");
        var actor=ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)??"anonymous";
        var target=ctx.Request.RouteValues.TryGetValue("id",out var id)?id?.ToString()??"":"";
        if(target.Length>100)target=target[..100];
        var watch=Stopwatch.StartNew();var status=500;
        try{await next(ctx);status=ctx.Response.StatusCode;}
        finally{
            if(api){
                metrics.Record(status,watch.ElapsedMilliseconds);
                logger.LogInformation("API {Method} {Route} {Status} {ElapsedMs}ms {TraceId}",ctx.Request.Method,route,status,watch.ElapsedMilliseconds,ctx.TraceIdentifier);
                var mutation=!HttpMethods.IsGet(ctx.Request.Method)&&!HttpMethods.IsHead(ctx.Request.Method)&&!HttpMethods.IsOptions(ctx.Request.Method);
                var audited=mutation&&(ctx.Request.Path.StartsWithSegments("/api/admin")||ctx.Request.Path.StartsWithSegments("/api/auth")||ctx.Request.Path.StartsWithSegments("/api/account"));
                if(audited&&route.Length>0){
                    try{
                        db.Audit.Add(new AuditRecord{CreatedUtc=DateTime.UtcNow,ActorId=actor,Operation=ctx.Request.Method+" "+route,Target=target,StatusCode=status,TraceId=ctx.TraceIdentifier});
                        await db.SaveChangesAsync();
                    }catch(Exception ex){logger.LogWarning(ex,"Security audit write failed for {TraceId}",ctx.TraceIdentifier);}
                }
            }
        }
    }
}
public sealed record PasswordChange(string? CurrentPassword,string? NewPassword);
public static class SecurityEndpoints
{
    public static void MapSecurityEndpoints(this WebApplication app){
        app.MapGet("/api/ready",async(DeskDb core,OperationsDb ops,ActivityDb activity,SecurityDb security,WorkflowDb workflow,CancellationToken ct)=>{
            try{
                var ready=await core.Database.CanConnectAsync(ct)&&await ops.Database.CanConnectAsync(ct)&&await activity.Database.CanConnectAsync(ct)&&await security.Database.CanConnectAsync(ct)&&await workflow.Database.CanConnectAsync(ct);
                return Results.Json(new{status=ready?"ready":"unavailable"},statusCode:ready?200:503);
            }catch(Exception){return Results.Json(new{status="unavailable"},statusCode:503);}
        });
        app.MapPost("/api/account/password",async(PasswordChange input,UserManager<AppUser> users,SignInManager<AppUser> signIn,ClaimsPrincipal principal)=>{
            if(string.IsNullOrEmpty(input.CurrentPassword)||string.IsNullOrEmpty(input.NewPassword)||input.CurrentPassword.Length>128||input.NewPassword.Length>128||input.CurrentPassword==input.NewPassword)
                return Results.BadRequest(new{error="Enter a different current and new password (maximum 128 characters)."});
            var user=await users.GetUserAsync(principal);if(user is null)return Results.Unauthorized();
            var result=await users.ChangePasswordAsync(user,input.CurrentPassword,input.NewPassword);
            if(!result.Succeeded)return Results.BadRequest(new{error=string.Join("; ",result.Errors.Select(e=>e.Description))});
            await signIn.SignOutAsync();
            return Results.Ok();
        }).RequireAuthorization().RequireRateLimiting("password");
        var admin=app.MapGroup("/api/admin/security").RequireAuthorization(p=>p.RequireRole("Admin"));
        admin.MapGet("/audit",async(SecurityDb db,DeskDb core,int? page)=>{
            var index=Math.Clamp(page??1,1,100000);
            var q=db.Audit.AsNoTracking();var total=await q.CountAsync();
            var items=await q.OrderByDescending(a=>a.Id).Skip((index-1)*50).Take(50).ToListAsync();
            var ids=items.Where(a=>a.ActorId!="anonymous").Select(a=>a.ActorId).Distinct().ToArray();
            var emails=await core.Users.AsNoTracking().Where(u=>ids.Contains(u.Id)).Select(u=>new{u.Id,u.Email}).ToDictionaryAsync(u=>u.Id,u=>u.Email);
            var rows=items.Select(a=>new{a.Id,a.ActorId,a.Operation,a.Target,a.StatusCode,a.TraceId,a.CreatedUtc,
                actorEmail=emails.GetValueOrDefault(a.ActorId)});
            return Results.Ok(new{items=rows,total,page=index,pageSize=50});
        });
        admin.MapGet("/status",async(SecurityDb db,RuntimeMetrics metrics,IConfiguration config)=>{
            var states=await db.Deliveries.AsNoTracking().GroupBy(d=>d.State).Select(g=>new{state=g.Key,count=g.Count()}).ToListAsync();
            return Results.Ok(new{runtime=metrics.Snapshot(),emailEnabled=config.GetValue<bool>("Email:Enabled"),emailStates=states,aiEnabled=config.GetValue<bool>("OpenRouter:Enabled")&&!string.IsNullOrWhiteSpace(config["OpenRouter:ApiKey"])});
        });
    }
}
