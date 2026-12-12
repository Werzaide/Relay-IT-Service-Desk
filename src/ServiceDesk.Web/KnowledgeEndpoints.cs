using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public sealed record ArticleInput(string? Title,string? Category,string? Body,bool Published,Guid? Version);
public sealed record MaintenanceInput(string? Action,string? Details);
public static class KnowledgeEndpoints
{
    private static string Id(ClaimsPrincipal p)=>p.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static bool Staff(ClaimsPrincipal p)=>p.IsInRole("Admin")||p.IsInRole("Agent");
    private static IResult Error(string e)=>Results.BadRequest(new{error=e});
    public static void MapKnowledgeEndpoints(this WebApplication app){
        var api=app.MapGroup("/api").RequireAuthorization();
        var staff=api.MapGroup("").RequireAuthorization(p=>p.RequireRole("Admin","Agent"));
        api.MapGet("/knowledge",async(KnowledgeDb db,ClaimsPrincipal p,string? search)=>{
            var q=db.Articles.AsNoTracking();if(!Staff(p))q=q.Where(a=>a.Published);
            if(!string.IsNullOrWhiteSpace(search)){var s=search.Trim();q=q.Where(a=>a.Title.Contains(s)||a.Body.Contains(s)||a.Category.Contains(s));}
            return Results.Ok(await q.OrderByDescending(a=>a.UpdatedUtc).Take(200).ToListAsync());
        });
        staff.MapPost("/knowledge",async(ArticleInput input,KnowledgeDb db,ClaimsPrincipal p)=>await WriteArticle(null,input,db,p));
        staff.MapPut("/knowledge/{id:int}",async(int id,ArticleInput input,KnowledgeDb db,ClaimsPrincipal p)=>await WriteArticle(id,input,db,p));
        api.MapPost("/assistant",async(AssistantInput input,TicketAssistant assistant,CancellationToken ct)=>{
            if(string.IsNullOrWhiteSpace(input.Title)||input.Title.Length>120||(input.Description?.Length??0)>4000)return Error("Enter a subject (max 120) and description (max 4000).");
            try{return Results.Ok(await assistant.Suggest(input,ct));}
            catch(AssistantUnavailable ex){return Results.Json(new{error=ex.Message},statusCode:ex.Status);}
        });
        api.MapGet("/notifications",async(KnowledgeDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);var q=db.Notices.AsNoTracking().Where(n=>n.UserId==uid);
            return Results.Ok(new{unread=await q.CountAsync(n=>!n.Read),items=await q.OrderByDescending(n=>n.CreatedUtc).ThenByDescending(n=>n.Id).Take(100).Select(n=>new{n.Id,n.TicketId,n.Message,n.CreatedUtc,n.Read}).ToListAsync()});
        });
        api.MapPost("/notifications/{id:int}/read",async(int id,KnowledgeDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);var n=await db.Notices.SingleOrDefaultAsync(n=>n.Id==id&&n.UserId==uid);
            if(n is null)return Results.NotFound();n.Read=true;await db.SaveChangesAsync();return Results.Ok();
        });
        api.MapPost("/notifications/read-all",async(KnowledgeDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);await db.Notices.Where(n=>n.UserId==uid&&!n.Read).ExecuteUpdateAsync(s=>s.SetProperty(n=>n.Read,true));return Results.Ok();
        });
        staff.MapGet("/assets/{id:int}/history",async(int id,KnowledgeDb db,OperationsDb ops)=>{
            if(!await ops.Assets.AnyAsync(a=>a.Id==id))return Results.NotFound();
            return Results.Ok(await db.History.AsNoTracking().Where(h=>h.AssetId==id).OrderByDescending(h=>h.CreatedUtc).Take(100).ToListAsync());
        });
        staff.MapPost("/assets/{id:int}/history",async(int id,MaintenanceInput input,KnowledgeDb db,OperationsDb ops,ClaimsPrincipal p)=>{
            if(!await ops.Assets.AnyAsync(a=>a.Id==id))return Results.NotFound();
            if(string.IsNullOrWhiteSpace(input.Action)||input.Action.Trim().Length>100||string.IsNullOrWhiteSpace(input.Details)||input.Details.Trim().Length>2000)return Error("Action and details required (100/2000 characters).");
            var h=new MaintenanceRecord{AssetId=id,ActorId=Id(p),Action=input.Action.Trim(),Details=input.Details.Trim(),CreatedUtc=DateTime.UtcNow};db.History.Add(h);await db.SaveChangesAsync();return Results.Ok(h);
        });
        api.MapGet("/sla/policy",(IConfiguration c)=>Results.Ok(new{businessHours=c.GetValue<bool>("Sla:BusinessHours"),startHour=Math.Clamp(c.GetValue("Sla:StartHour",9),0,23),endHour=Math.Clamp(c.GetValue("Sla:EndHour",17),Math.Clamp(c.GetValue("Sla:StartHour",9),0,23)+1,24),timezone="UTC",escalationEnabled=c.GetValue("Sla:EscalationEnabled",true)}));
    }
    private static async Task<IResult> WriteArticle(int? id,ArticleInput input,KnowledgeDb db,ClaimsPrincipal p){
        if(string.IsNullOrWhiteSpace(input.Title)||input.Title.Trim().Length>160||string.IsNullOrWhiteSpace(input.Body)||input.Body.Trim().Length>12000||!Enum.TryParse<Category>(input.Category,false,out var c)||!Enum.IsDefined(c)||c.ToString()!=input.Category)return Error("Valid title, category and article text required.");
        var article=id.HasValue?await db.Articles.FindAsync(id.Value):new Article();
        if(article is null)return Results.NotFound();
        if(id.HasValue&&article.Version!=input.Version)return Results.Conflict(new{error="Article changed; reload before saving."});
        if(!id.HasValue)db.Articles.Add(article);
        article.Title=input.Title.Trim();article.Category=input.Category!;article.Body=input.Body.Trim();article.Published=input.Published;article.AuthorId=Id(p);article.UpdatedUtc=DateTime.UtcNow;article.Version=Guid.NewGuid();
        try{await db.SaveChangesAsync();}catch(DbUpdateConcurrencyException){return Results.Conflict(new{error="Article changed; reload before saving."});}
        return Results.Ok(article);
    }
}
