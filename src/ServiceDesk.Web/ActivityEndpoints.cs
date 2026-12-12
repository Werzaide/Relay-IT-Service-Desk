using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public static class ActivityEndpoints
{
    private static string Id(ClaimsPrincipal p)=>p.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static IResult Error(string e)=>Results.BadRequest(new{error=e});
    public static void MapActivityEndpoints(this WebApplication app){
        var api=app.MapGroup("/api").RequireAuthorization();
        api.MapPost("/assistant",async(AssistantInput input,TicketAssistant assistant,CancellationToken ct)=>{
            if(string.IsNullOrWhiteSpace(input.Title)||input.Title.Length>120||(input.Description?.Length??0)>4000)return Error("Enter a subject (max 120) and description (max 4000).");
            try{return Results.Ok(await assistant.Suggest(input,ct));}
            catch(AssistantUnavailable ex){return Results.Json(new{error=ex.Message},statusCode:ex.Status);}
        }).RequireRateLimiting("assistant");
        api.MapGet("/notifications",async(ActivityDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);var q=db.Notices.AsNoTracking().Where(n=>n.UserId==uid);
            return Results.Ok(new{unread=await q.CountAsync(n=>!n.Read),items=await q.OrderByDescending(n=>n.CreatedUtc).ThenByDescending(n=>n.Id).Take(100).Select(n=>new{n.Id,n.TicketId,n.Message,n.CreatedUtc,n.Read}).ToListAsync()});
        });
        api.MapPost("/notifications/{id:int}/read",async(int id,ActivityDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);var n=await db.Notices.SingleOrDefaultAsync(n=>n.Id==id&&n.UserId==uid);
            if(n is null)return Results.NotFound();n.Read=true;await db.SaveChangesAsync();return Results.Ok();
        });
        api.MapPost("/notifications/read-all",async(ActivityDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);await db.Notices.Where(n=>n.UserId==uid&&!n.Read).ExecuteUpdateAsync(s=>s.SetProperty(n=>n.Read,true));return Results.Ok();
        });
        api.MapGet("/sla/policy",(IConfiguration c)=>Results.Ok(new{businessHours=c.GetValue<bool>("Sla:BusinessHours"),startHour=Math.Clamp(c.GetValue("Sla:StartHour",9),0,23),endHour=Math.Clamp(c.GetValue("Sla:EndHour",17),Math.Clamp(c.GetValue("Sla:StartHour",9),0,23)+1,24),timezone="UTC",escalationEnabled=c.GetValue("Sla:EscalationEnabled",true)}));
    }
}
