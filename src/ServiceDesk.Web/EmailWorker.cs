using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class EmailWorker(IServiceScopeFactory scopes,IConfiguration config,IHostEnvironment environment,ILogger<EmailWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct){
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        do{
            try{if(config.GetValue<bool>("Email:Enabled"))await Deliver(ct);}
            catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
            catch(Exception ex){logger.LogWarning("Email worker failed: {ErrorType}",ex.GetType().Name);}
        }while(await timer.WaitForNextTickAsync(ct));
    }
    private async Task Deliver(CancellationToken ct){
        var host=config["Email:Host"];var from=config["Email:From"];
        var ssl=config.GetValue("Email:StartTls",true);
        if(string.IsNullOrWhiteSpace(host)||!MailAddress.TryCreate(from,out var sender)||(!ssl&&!environment.IsDevelopment()))return;
        await using var scope=scopes.CreateAsyncScope();
        var activity=scope.ServiceProvider.GetRequiredService<ActivityDb>();
        var security=scope.ServiceProvider.GetRequiredService<SecurityDb>();
        var users=scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var core=scope.ServiceProvider.GetRequiredService<DeskDb>();
        var now=DateTime.UtcNow;
        var recent=await activity.Notices.AsNoTracking().Where(n=>n.CreatedUtc>=now.AddHours(-24)).OrderBy(n=>n.Id).ToListAsync(ct);
        var ids=recent.Select(n=>n.Id).ToHashSet();
        var records=(await security.Deliveries.ToListAsync(ct)).Where(d=>ids.Contains(d.NoticeId)).ToDictionary(d=>d.NoticeId);
        int processed=0;
        foreach(var notice in recent){
            if(processed>=20)break;
            records.TryGetValue(notice.Id,out var record);
            if(record!=null&&(record.State!="Pending"||record.NextAttemptUtc>now))continue;
            processed++;
            if(record is null){
                record=new EmailDelivery{NoticeId=notice.Id,UpdatedUtc=now};
                security.Deliveries.Add(record);await security.SaveChangesAsync(ct);
            }
            var user=await users.FindByIdAsync(notice.UserId);
            var ticket=await core.Tickets.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==notice.TicketId,ct);
            var permitted=user!=null&&ticket!=null&&(ticket.RequesterId==user.Id||ticket.AssigneeId==user.Id||await users.IsInRoleAsync(user,"Admin"));
            if(!permitted||user?.Email is null||user.Email.EndsWith(".local",StringComparison.OrdinalIgnoreCase)||!MailAddress.TryCreate(user.Email,out var recipient)){
                record.State="Skipped";record.UpdatedUtc=now;await security.SaveChangesAsync(ct);continue;
            }
            record.Attempts++;record.UpdatedUtc=now;
            record.NextAttemptUtc=now.AddMinutes(5*record.Attempts);
            await security.SaveChangesAsync(ct);
            try{
                using var mail=new MailMessage(sender,recipient){Subject="Relay service desk update",Body=$"Ticket REL-{notice.TicketId:D4} has an update. Sign in to your Relay workspace for details."};
                using var smtp=new SmtpClient(host,config.GetValue("Email:Port",587)){EnableSsl=ssl};
                var username=config["Email:Username"];
                if(!string.IsNullOrWhiteSpace(username))smtp.Credentials=new NetworkCredential(username,config["Email:Password"]);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                await smtp.SendMailAsync(mail,timeout.Token);
                record.State="Sent";
            }catch(Exception ex) when(!ct.IsCancellationRequested){
                if(record.Attempts>=3)record.State="Failed";
                logger.LogWarning("SMTP attempt failed for notice {NoticeId}: {ErrorType}",notice.Id,ex.GetType().Name);
            }
            record.UpdatedUtc=DateTime.UtcNow;
            await security.SaveChangesAsync(ct);
        }
    }
}
