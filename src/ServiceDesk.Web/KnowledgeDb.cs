using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class Article
{
    public int Id {get;set;} public string Title {get;set;}=""; public string Category {get;set;}="";
    public string Body {get;set;}=""; public bool Published {get;set;} public string AuthorId {get;set;}="";
    public DateTime UpdatedUtc {get;set;} public Guid Version {get;set;}=Guid.NewGuid();
}
public sealed class DeskNotice
{
    public int Id {get;set;} public string UserId {get;set;}=""; public int TicketId {get;set;}
    public string Message {get;set;}=""; public DateTime CreatedUtc {get;set;} public bool Read {get;set;}
    public string? DedupKey {get;set;}
}
public sealed class MaintenanceRecord
{
    public int Id {get;set;} public int AssetId {get;set;} public string ActorId {get;set;}="";
    public string Action {get;set;}=""; public string Details {get;set;}=""; public DateTime CreatedUtc {get;set;}
}
public sealed class KnowledgeDb(DbContextOptions<KnowledgeDb> options):DbContext(options)
{
    public DbSet<Article> Articles=>Set<Article>(); public DbSet<DeskNotice> Notices=>Set<DeskNotice>(); public DbSet<MaintenanceRecord> History=>Set<MaintenanceRecord>();
    protected override void OnModelCreating(ModelBuilder b){
        b.Entity<Article>().Property(a=>a.Title).HasMaxLength(160);
        b.Entity<Article>().Property(a=>a.Category).HasMaxLength(40);
        b.Entity<Article>().Property(a=>a.Body).HasMaxLength(12000);
        b.Entity<Article>().Property(a=>a.Version).IsConcurrencyToken();
        b.Entity<DeskNotice>().Property(n=>n.UserId).HasMaxLength(450);
        b.Entity<DeskNotice>().Property(n=>n.DedupKey).HasMaxLength(200);
        b.Entity<DeskNotice>().HasIndex(n=>new{n.UserId,n.CreatedUtc});
        b.Entity<DeskNotice>().HasIndex(n=>n.DedupKey).IsUnique().HasFilter("DedupKey IS NOT NULL");
        b.Entity<DeskNotice>().Property(n=>n.Message).HasMaxLength(200);
        b.Entity<MaintenanceRecord>().HasIndex(h=>new{h.AssetId,h.CreatedUtc});
        b.Entity<MaintenanceRecord>().Property(h=>h.Action).HasMaxLength(100);
        b.Entity<MaintenanceRecord>().Property(h=>h.Details).HasMaxLength(2000);
    }
}
public static class KnowledgeSeed
{
    public static async Task Initialize(KnowledgeDb db){
        if(await db.Articles.AnyAsync())return;
        foreach(var (title,category,body) in new[]{
            ("Troubleshoot a VPN connection","Network","1. Verify internet access.\n2. Confirm VPN client settings with IT.\n3. Check whether the account or MFA prompt is blocked.\n4. Record the exact error and contact support if it persists."),
            ("Reset a forgotten password","Access","Use your organization's approved password reset portal. Never share passwords or MFA codes. If the reset fails, contact the service desk for identity verification."),
            ("Diagnose laptop battery problems","Hardware","Check the charger and battery health through the operating system. Save your work before testing. Contact IT for swelling, overheating or sudden power loss."),
            ("Resolve application startup errors","Software","Record the error message, check approved updates and restart the application. Do not disable security controls. Open a ticket with the application version if the issue persists.")
        })db.Articles.Add(new Article{Title=title,Category=category,Body=body,Published=true,AuthorId="demo",UpdatedUtc=DateTime.UtcNow});
        await db.SaveChangesAsync();
    }
}
