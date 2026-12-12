using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public sealed record AttachmentInput(string? Name,string? Data);
public sealed record NoteInput(string? Body);
public sealed record FeedbackInput(int Rating,string? Comment);
public sealed record AssignmentInput(string? AssigneeId);
public sealed record AnalysisInput(string? Mode);
public static class WorkflowEndpoints
{
    private static string Id(ClaimsPrincipal p)=>p.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private static bool Staff(ClaimsPrincipal p)=>p.IsInRole("Admin")||p.IsInRole("Agent");
    private static IQueryable<Ticket> Visible(DeskDb db,ClaimsPrincipal p){
        var uid=Id(p);return Staff(p)?db.Tickets:db.Tickets.Where(t=>t.RequesterId==uid);
    }
    private static IResult Error(string e)=>Results.BadRequest(new{error=e});
    public static void MapWorkflowEndpoints(this WebApplication app){
        var api=app.MapGroup("/api").RequireAuthorization();
        var staff=api.MapGroup("").RequireAuthorization(p=>p.RequireRole("Admin","Agent"));
        var admin=api.MapGroup("/admin").RequireAuthorization(p=>p.RequireRole("Admin"));
        api.MapGet("/tickets/{id:int}/attachments",async(int id,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            if(!await Visible(core,p).AnyAsync(t=>t.Id==id))return Results.NotFound();
            return Results.Ok(await db.Attachments.AsNoTracking().Where(a=>a.TicketId==id).OrderBy(a=>a.Id).Select(a=>new{a.Id,a.Name,a.Size,a.CreatedUtc}).ToListAsync());
        });
        api.MapPost("/tickets/{id:int}/attachments",async(int id,AttachmentInput input,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            var t=await Visible(core,p).AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id);
            if(t is null)return Results.NotFound();
            if(t.Status==TicketStatus.Closed)return Error("Reopen the ticket before adding attachments.");
            var name=input.Name?.Trim()??"";
            if(name.Length is <1 or >120||name.Any(c=>char.IsControl(c)||c is '/' or '\\')||input.Data is null||input.Data.Length>6990512)return Error("Invalid filename or file exceeds 5 MiB.");
            var ext=Path.GetExtension(name).ToLowerInvariant();
            if(ext is not (".png" or ".jpg" or ".jpeg" or ".pdf" or ".txt"))return Error("Allowed files: PNG, JPEG, PDF and TXT.");
            byte[] data;
            try{data=Convert.FromBase64String(input.Data);}catch(FormatException){return Error("Invalid attachment encoding.");}
            if(data.Length is <1 or >5242880)return Error("File must be between 1 byte and 5 MiB.");
            bool valid=ext switch{
                ".png"=>data.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}),
                ".jpg" or ".jpeg"=>data.AsSpan().StartsWith(new byte[]{255,216,255}),
                ".pdf"=>data.AsSpan().StartsWith("%PDF-"u8),
                _=>!data.Contains((byte)0)
            };
            if(!valid)return Error("File content does not match the permitted format.");
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if(await db.Attachments.CountAsync(a=>a.TicketId==id)>=10)return Error("Maximum 10 attachments per ticket.");
            var file=new TicketAttachment{TicketId=id,Name=name,Content=data,Size=data.Length,CreatedUtc=DateTime.UtcNow};
            db.Attachments.Add(file);await db.SaveChangesAsync();await tx.CommitAsync();
            return Results.Ok(new{file.Id,file.Name,file.Size,file.CreatedUtc});
        });
        api.MapGet("/tickets/{id:int}/attachments/{fileId:int}",async(int id,int fileId,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            if(!await Visible(core,p).AnyAsync(t=>t.Id==id))return Results.NotFound();
            var a=await db.Attachments.AsNoTracking().SingleOrDefaultAsync(a=>a.TicketId==id&&a.Id==fileId);
            return a is null?Results.NotFound():Results.File(a.Content,"application/octet-stream",a.Name);
        });
        staff.MapGet("/tickets/{id:int}/notes",async(int id,DeskDb core,WorkflowDb db)=>{
            if(!await core.Tickets.AnyAsync(t=>t.Id==id))return Results.NotFound();
            return Results.Ok(await db.Notes.AsNoTracking().Where(n=>n.TicketId==id).OrderByDescending(n=>n.Id).Take(100).ToListAsync());
        });
        staff.MapPost("/tickets/{id:int}/notes",async(int id,NoteInput input,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            var t=await core.Tickets.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id);
            if(t is null)return Results.NotFound();
            if(t.Status==TicketStatus.Closed)return Error("Reopen the ticket before adding notes.");
            var body=input.Body?.Trim()??"";
            if(body.Length is <1 or >2000)return Error("Note: 1–2000 characters.");
            db.Notes.Add(new InternalNote{TicketId=id,AuthorId=Id(p),Body=body,CreatedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync();return Results.Ok();
        });
        api.MapGet("/tickets/{id:int}/feedback",async(int id,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            var t=await Visible(core,p).AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id);
            if(t is null)return Results.NotFound();
            return Results.Ok(new{canRate=t.RequesterId==Id(p)&&(t.Status is TicketStatus.Resolved or TicketStatus.Closed),feedback=await db.Feedback.AsNoTracking().SingleOrDefaultAsync(f=>f.TicketId==id)});
        });
        api.MapPost("/tickets/{id:int}/feedback",async(int id,FeedbackInput input,DeskDb core,WorkflowDb db,ClaimsPrincipal p)=>{
            var uid=Id(p);var t=await core.Tickets.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id&&t.RequesterId==uid);
            if(t is null)return Results.NotFound();
            if(t.Status is not (TicketStatus.Resolved or TicketStatus.Closed))return Error("Rate support after resolution.");
            if(input.Rating is <1 or >5||(input.Comment?.Length??0)>1000)return Error("Rating must be 1–5; comment max 1000 characters.");
            if(await db.Feedback.AnyAsync(f=>f.TicketId==id))return Results.Conflict(new{error="Feedback already submitted."});
            db.Feedback.Add(new TicketFeedback{TicketId=id,Rating=input.Rating,Comment=input.Comment?.Trim()??"",CreatedUtc=DateTime.UtcNow});
            try{await db.SaveChangesAsync();}catch(DbUpdateException){return Results.Conflict(new{error="Feedback already submitted."});}
            return Results.Ok();
        });
        staff.MapPost("/tickets/{id:int}/analysis",async(int id,AnalysisInput input,DeskDb core,TicketAssistant assistant,CancellationToken ct)=>{
            if(input.Mode is not ("summary" or "resolution"))return Error("Invalid analysis mode.");
            var t=await core.Tickets.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id,ct);
            if(t is null)return Results.NotFound();
            var comments=await core.Set<TicketComment>().AsNoTracking().Where(c=>c.TicketId==id).OrderByDescending(c=>c.Id).Take(20).Select(c=>c.Body).ToListAsync(ct);
            comments.Reverse();
            var transcript=$"Status: {t.Status}\nDescription: {t.Description}\nRecent public comments:\n"+string.Join("\n---\n",comments);
            if(transcript.Length>16000)transcript=transcript[..16000];
            try{return Results.Ok(await assistant.Analyze(t.Title,transcript,input.Mode,ct));}
            catch(AssistantUnavailable ex){return Results.Json(new{error=ex.Message},statusCode:ex.Status);}
        }).RequireRateLimiting("assistant");
        api.MapGet("/board",async(DeskDb core,ClaimsPrincipal p)=>{
            var q=Visible(core,p).AsNoTracking();var columns=new List<object>();
            foreach(var state in Enum.GetValues<TicketStatus>()){
                var group=q.Where(t=>t.Status==state);
                columns.Add(new{status=state,total=await group.CountAsync(),items=await group.OrderByDescending(t=>t.UpdatedUtc).ThenByDescending(t=>t.Id).Take(100).Select(t=>new{t.Id,t.Title,t.Category,t.Priority,t.Status,t.AssigneeId,t.Version,t.DueUtc}).ToListAsync()});
            }
            return Results.Ok(columns);
        });
        api.MapGet("/search",async(string? q,DeskDb core,OperationsDb ops,ClaimsPrincipal p)=>{
            var s=q?.Trim()??"";if(s.Length is <2 or >120)return Error("Search requires 2–120 characters.");
            var tickets=Visible(core,p).AsNoTracking().Where(t=>t.Title.Contains(s)||t.Description.Contains(s));
            if(int.TryParse(s.StartsWith("REL-",StringComparison.OrdinalIgnoreCase)?s[4..]:s,out int id))
                tickets=Visible(core,p).AsNoTracking().Where(t=>t.Id==id||t.Title.Contains(s)||t.Description.Contains(s));
            var matches=await tickets.OrderByDescending(t=>t.UpdatedUtc).Take(30).Select(t=>new{t.Id,t.Title,t.Status,t.Priority}).ToListAsync();
            var assets=new List<object>();var people=new List<object>();
            if(Staff(p))assets=(await ops.Assets.AsNoTracking().Where(a=>a.Tag.Contains(s)||a.Name.Contains(s)).OrderBy(a=>a.Tag).Take(30).Select(a=>new{a.Id,a.Tag,a.Name,a.Status}).ToListAsync()).Cast<object>().ToList();
            if(p.IsInRole("Admin"))people=(await core.Users.AsNoTracking().Where(u=>u.Email!=null&&u.Email.Contains(s)).OrderBy(u=>u.Email).Take(30).Select(u=>new{u.Id,u.Email}).ToListAsync()).Cast<object>().ToList();
            return Results.Ok(new{tickets=matches,assets,people});
        });
        admin.MapGet("/assignment-rules",async(WorkflowDb db)=>Results.Ok(await db.Rules.AsNoTracking().ToListAsync()));
        admin.MapPut("/assignment-rules/{category}",async(Category category,AssignmentInput input,WorkflowDb db,UserManager<AppUser> users)=>{
            if(!Enum.IsDefined(category))return Error("Invalid category.");
            var rule=await db.Rules.FindAsync(category);
            if(string.IsNullOrWhiteSpace(input.AssigneeId)){
                if(rule!=null)db.Rules.Remove(rule);
            }else{
                var user=await users.FindByIdAsync(input.AssigneeId);
                if(user is null||!(await users.IsInRoleAsync(user,"Agent")||await users.IsInRoleAsync(user,"Admin")))return Error("Select an active staff account.");
                if(rule is null)db.Rules.Add(new AssignmentRule{Category=category,AssigneeId=user.Id});else rule.AssigneeId=user.Id;
            }
            await db.SaveChangesAsync();return Results.Ok();
        });
        staff.MapGet("/analytics",async(DeskDb core,WorkflowDb db,OperationsDb ops)=>{
            var now=DateTime.UtcNow;
            var tickets=await core.Tickets.AsNoTracking().Select(t=>new{t.Id,t.CreatedUtc,t.DueUtc,t.Status,t.AssigneeId}).ToListAsync();
            var events=await core.Set<TicketEvent>().AsNoTracking().Where(e=>e.Action.StartsWith("Status:")&&e.Action.EndsWith("→ Resolved")).Select(e=>new{e.TicketId,e.CreatedUtc}).ToListAsync();
            var first=events.GroupBy(e=>e.TicketId).ToDictionary(g=>g.Key,g=>g.Min(e=>e.CreatedUtc));
            var measured=tickets.Where(t=>first.ContainsKey(t.Id)).ToList();
            var avg=measured.Count==0?(double?)null:Math.Round(measured.Average(t=>(first[t.Id]-t.CreatedUtc).TotalHours),2);
            var met=measured.Count(t=>first[t.Id]<=t.DueUtc);
            var feedback=await db.Feedback.AsNoTracking().Select(f=>f.Rating).ToListAsync();
            var teams=await ops.Teams.AsNoTracking().ToListAsync();var routes=await ops.Routes.AsNoTracking().ToListAsync();
            var byTeam=teams.Select(team=>{
                var ids=routes.Where(r=>r.TeamId==team.Id).Select(r=>r.TicketId).ToHashSet();
                var rows=tickets.Where(t=>ids.Contains(t.Id)).ToList();
                return new{team=team.Name,total=rows.Count,active=rows.Count(t=>t.Status is TicketStatus.Open or TicketStatus.InProgress),resolved=rows.Count(t=>t.Status is TicketStatus.Resolved or TicketStatus.Closed),overdue=rows.Count(t=>(t.Status is TicketStatus.Open or TicketStatus.InProgress)&&t.DueUtc<now)};
            });
            return Results.Ok(new{measured=measured.Count,averageResolutionHours=avg,slaMet=met,slaRate=measured.Count==0?(double?)null:Math.Round(100.0*met/measured.Count,1),feedbackCount=feedback.Count,averageRating=feedback.Count==0?(double?)null:Math.Round(feedback.Average(),2),teams=byTeam});
        });
    }
}
