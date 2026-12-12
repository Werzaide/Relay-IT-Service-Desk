using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public sealed class DeskNotifications(KnowledgeDb db,ILogger<DeskNotifications> logger)
{
    public async Task TicketChanged(Ticket ticket,string actor,string action){
        try{
            foreach(var user in new[]{ticket.RequesterId,ticket.AssigneeId}.Where(u=>u!=null&&u!=actor).Distinct())
                db.Notices.Add(new DeskNotice{UserId=user!,TicketId=ticket.Id,Message=action,CreatedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync();
        }catch(Exception e){logger.LogWarning(e,"Notification write failed after ticket commit");db.ChangeTracker.Clear();}
    }
    public async Task AssetChanged(Asset asset,string actor,string before){
        try{
            db.History.Add(new MaintenanceRecord{AssetId=asset.Id,ActorId=actor,Action="Asset saved",Details=$"{before} → {asset.Status}",CreatedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync();
        }catch(Exception e){logger.LogWarning(e,"Asset history write failed after asset commit");db.ChangeTracker.Clear();}
    }
}
public sealed class SlaWorker(IServiceScopeFactory scopes,IConfiguration config,ILogger<SlaWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken){
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do{
            try{await Scan(stoppingToken);}catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){return;}catch(Exception ex){logger.LogWarning(ex,"Service desk background scan failed");}
        }while(await timer.WaitForNextTickAsync(stoppingToken));
    }
    private async Task Scan(CancellationToken ct){
        if(!config.GetValue("Sla:EscalationEnabled",true))return;
        await using var scope=scopes.CreateAsyncScope();
        var core=scope.ServiceProvider.GetRequiredService<DeskDb>();var db=scope.ServiceProvider.GetRequiredService<KnowledgeDb>();
        var users=scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var hub=scope.ServiceProvider.GetRequiredService<IHubContext<DeskHub>>();
        var now=DateTime.UtcNow;
        var active=await core.Tickets.AsNoTracking().Where(t=>(t.Status==TicketStatus.Open||t.Status==TicketStatus.InProgress)&&t.DueUtc<now).OrderBy(t=>t.Id).ToListAsync(ct);
        var admins=await users.GetUsersInRoleAsync("Admin");
        foreach(var ticket in active){
            var recipient=ticket.AssigneeId is not null?new[]{ticket.AssigneeId}:admins.Select(a=>a.Id).ToArray();
            var changed=false;
            foreach(var user in recipient){
                var key=$"{ticket.Id}:{ticket.DueUtc.Ticks}:{user}";
                if(await db.Notices.AnyAsync(n=>n.DedupKey==key,ct))continue;
                db.Notices.Add(new DeskNotice{UserId=user,TicketId=ticket.Id,Message="SLA overdue — escalation required",DedupKey=key,CreatedUtc=now});
                changed=true;
            }
            if(changed){await db.SaveChangesAsync(ct);await hub.Clients.Group("staff").SendAsync("Changed",ct);}
        }
    }
}
