using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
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
public sealed class ActivityDb(DbContextOptions<ActivityDb> options):DbContext(options)
{
    public DbSet<DeskNotice> Notices=>Set<DeskNotice>(); public DbSet<MaintenanceRecord> History=>Set<MaintenanceRecord>();
    protected override void OnModelCreating(ModelBuilder b){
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
