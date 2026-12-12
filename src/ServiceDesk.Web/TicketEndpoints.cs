using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;

public static class TicketEndpoints
{
    private static bool Staff(ClaimsPrincipal p) => p.IsInRole("Admin") || p.IsInRole("Agent");
    private static string Id(ClaimsPrincipal p) => p.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static IQueryable<Ticket> Visible(DeskDb db, ClaimsPrincipal p) { var id = Id(p); return Staff(p) ? db.Tickets : db.Tickets.Where(t => t.RequesterId == id); }
    private static object Summary(Ticket t, DateTime now) => new { t.Id, t.Title, t.Category, t.Priority, t.Status, requester = t.Requester.Email, assignee = t.Assignee?.Email, t.AssigneeId, t.CreatedUtc, t.UpdatedUtc, t.DueUtc, overdue = TicketRules.IsOverdue(t.DueUtc, now, t.Status), t.Version };
    private static IQueryable<Ticket> WithUsers(IQueryable<Ticket> q) => q.Include(t => t.Requester).Include(t => t.Assignee);
    private static IResult Error(string msg) => Results.BadRequest(new { error = msg });
    public static void MapTicketEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapGet("/tickets", async (DeskDb db, ClaimsPrincipal p, TicketStatus? status, Priority? priority, string? search, int? page, bool? overdue, bool? done) => {
            var q = Visible(db,p).AsNoTracking();
            if (status.HasValue) q=q.Where(t=>t.Status==status);
            if (done==true) q=q.Where(t=>t.Status==TicketStatus.Resolved||t.Status==TicketStatus.Closed);
            if (overdue==true){var cutoff=DateTime.UtcNow;q=q.Where(t=>(t.Status==TicketStatus.Open||t.Status==TicketStatus.InProgress)&&t.DueUtc<cutoff);}
            if (priority.HasValue) q=q.Where(t=>t.Priority==priority);
            if (!string.IsNullOrWhiteSpace(search)) { var s=search.Trim(); q=q.Where(t=>t.Title.Contains(s)||t.Description.Contains(s)); }
            var total=await q.CountAsync();
            var current=Math.Clamp(page??1,1,1000000);
            var rows=await WithUsers(q).OrderByDescending(t=>t.UpdatedUtc).ThenByDescending(t=>t.Id).Skip((current-1)*25).Take(25).ToListAsync();
            var now=DateTime.UtcNow;
            return Results.Ok(new { items=rows.Select(t=>Summary(t,now)), total, page=current, pageSize=25 });
        });
        api.MapGet("/dashboard/priorities", async (DeskDb db, ClaimsPrincipal p) => {
            var rows = await Visible(db,p).GroupBy(t=>t.Priority).Select(g=>new {priority=g.Key,count=g.Count()}).ToListAsync();
            return Results.Ok(rows);
        });
        api.MapGet("/dashboard", async (DeskDb db, ClaimsPrincipal p) => {
            var q=Visible(db,p); var now=DateTime.UtcNow;
            return Results.Ok(new { total=await q.CountAsync(), open=await q.CountAsync(t=>t.Status==TicketStatus.Open), inProgress=await q.CountAsync(t=>t.Status==TicketStatus.InProgress), resolved=await q.CountAsync(t=>t.Status==TicketStatus.Resolved || t.Status==TicketStatus.Closed), overdue=await q.CountAsync(t=>(t.Status==TicketStatus.Open || t.Status==TicketStatus.InProgress) && t.DueUtc<now) });
        });
        api.MapGet("/tickets/{id:int}", async (int id, DeskDb db, ClaimsPrincipal p) => {
            var t=await WithUsers(Visible(db,p)).AsNoTracking().Include(t=>t.Comments).ThenInclude(c=>c.Author).Include(t=>t.Events).ThenInclude(e=>e.Actor).AsSplitQuery().SingleOrDefaultAsync(t=>t.Id==id);
            if(t is null) return Results.NotFound();
            return Results.Ok(new { ticket=Summary(t,DateTime.UtcNow), t.Description, comments=t.Comments.OrderBy(c=>c.CreatedUtc).ThenBy(c=>c.Id).Select(c=>new { c.Id,c.Body,c.CreatedUtc,author=c.Author.Email }), events=t.Events.OrderByDescending(e=>e.CreatedUtc).ThenByDescending(e=>e.Id).Select(e=>new { e.Id,e.Action,e.CreatedUtc,actor=e.Actor.Email }) });
        });
        api.MapPost("/tickets", async (NewTicket input, DeskDb db, ClaimsPrincipal p, IHubContext<DeskHub> hub, DeskNotifications notifications, IConfiguration configuration, WorkflowDb workflow, UserManager<AppUser> users) => {
            var title=input.Title?.Trim()??""; var desc=input.Description?.Trim()??"";
            if(title.Length is < 4 or > 120 || desc.Length is < 10 or > 4000) return Error("Title: 4–120 characters. Description: 10–4000 characters.");
            if(!Enum.IsDefined(input.Category)||!Enum.IsDefined(input.Priority)) return Error("Invalid category or priority.");
            var now=DateTime.UtcNow;
            var t=new Ticket { Title=title,Description=desc,Category=input.Category,Priority=input.Priority,Status=TicketStatus.Open,RequesterId=Id(p),CreatedUtc=now,UpdatedUtc=now,DueUtc=SlaCalendar.Deadline(now,input.Priority,configuration),Events=[new(){ActorId=Id(p),Action="Ticket created",CreatedUtc=now}] };
            var rule=await workflow.Rules.AsNoTracking().SingleOrDefaultAsync(r=>r.Category==t.Category);
            if(rule!=null){
                var assignee=await users.FindByIdAsync(rule.AssigneeId);
                if(assignee!=null&&(await users.IsInRoleAsync(assignee,"Agent")||await users.IsInRoleAsync(assignee,"Admin"))){
                    t.AssigneeId=assignee.Id;
                    t.Events.Add(new TicketEvent{ActorId=Id(p),Action="Automatically assigned by category rule",CreatedUtc=now});
                }
            }
            db.Tickets.Add(t); await db.SaveChangesAsync(); await notifications.TicketChanged(t,Id(p),"Ticket created"); await DeskHub.Notify(hub,t.RequesterId); return Results.Created($"/api/tickets/{t.Id}",new {t.Id});
        });
        api.MapGet("/agents", async (UserManager<AppUser> users) => {
            var agents=await users.GetUsersInRoleAsync("Agent"); var admins=await users.GetUsersInRoleAsync("Admin");
            return Results.Ok(agents.Concat(admins).DistinctBy(u=>u.Id).OrderBy(u=>u.Email).Select(u=>new {u.Id,u.Email}));
        }).RequireAuthorization(policy=>policy.RequireRole("Agent","Admin"));
        api.MapPatch("/tickets/{id:int}", async (int id, UpdateTicket input, DeskDb db, ClaimsPrincipal p, UserManager<AppUser> users, IHubContext<DeskHub> hub, DeskNotifications notifications, IConfiguration configuration) => {
            var t=await db.Tickets.SingleOrDefaultAsync(t=>t.Id==id); if(t is null) return Results.NotFound();
            if(input.Version!=t.Version) return Results.Conflict(new {error="Ticket changed. Reload and retry."});
            if(!Enum.IsDefined(input.Status)||!Enum.IsDefined(input.Priority)) return Error("Invalid status or priority.");
            if(input.Status!=t.Status && !TicketRules.CanTransition(t.Status,input.Status)) return Error("Invalid status transition.");
            var assignee=string.IsNullOrWhiteSpace(input.AssigneeId)?null:input.AssigneeId;
            if(assignee is not null) { var user=await users.FindByIdAsync(assignee); if(user is null || !(await users.IsInRoleAsync(user,"Agent") || await users.IsInRoleAsync(user,"Admin"))) return Error("Assignee must be an agent or admin."); }
            var now=DateTime.UtcNow;
            void Log(string action) => t.Events.Add(new TicketEvent{ActorId=Id(p),Action=action,CreatedUtc=now});
            if(t.Status!=input.Status) { Log($"Status: {t.Status} → {input.Status}"); t.Status=input.Status; }
            if(t.Priority!=input.Priority) { Log($"Priority: {t.Priority} → {input.Priority}"); t.Priority=input.Priority; t.DueUtc=SlaCalendar.Deadline(t.CreatedUtc,t.Priority,configuration); }
            if(t.AssigneeId!=assignee) { var old=t.AssigneeId is null?null:await users.FindByIdAsync(t.AssigneeId); var next=assignee is null?null:await users.FindByIdAsync(assignee); Log($"Assignee: {old?.Email??"Unassigned"} → {next?.Email??"Unassigned"}"); t.AssigneeId=assignee; }
            t.UpdatedUtc=now; t.Version=Guid.NewGuid();
            try { await db.SaveChangesAsync(); } catch(DbUpdateConcurrencyException) { return Results.Conflict(new {error="Ticket changed. Reload and retry."}); }
            await notifications.TicketChanged(t,Id(p),"Ticket updated");
            await DeskHub.Notify(hub,t.RequesterId);
            return Results.Ok(new {t.Id,t.Version});
        }).RequireAuthorization(policy=>policy.RequireRole("Agent","Admin"));
        api.MapPost("/tickets/{id:int}/comments", async (int id, NewComment input, DeskDb db, ClaimsPrincipal p, IHubContext<DeskHub> hub, DeskNotifications notifications) => {
            var body=input.Body?.Trim()??""; if(body.Length is < 1 or > 2000) return Error("Comment: 1–2000 characters.");
            var t=await Visible(db,p).SingleOrDefaultAsync(t=>t.Id==id); if(t is null) return Results.NotFound();
            if(t.Status==TicketStatus.Closed) return Error("Closed tickets cannot be commented on until reopened.");
            var now=DateTime.UtcNow; t.Comments.Add(new TicketComment{AuthorId=Id(p),Body=body,CreatedUtc=now}); t.Events.Add(new TicketEvent{ActorId=Id(p),Action="Comment added",CreatedUtc=now}); t.UpdatedUtc=now; t.Version=Guid.NewGuid();
            try { await db.SaveChangesAsync(); } catch(DbUpdateConcurrencyException) { return Results.Conflict(new {error="Ticket changed. Reload and retry."}); }
            await notifications.TicketChanged(t,Id(p),"Comment added");
            await DeskHub.Notify(hub,t.RequesterId);
            return Results.Ok();
        });
    }
}
