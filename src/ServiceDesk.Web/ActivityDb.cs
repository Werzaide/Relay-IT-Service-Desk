using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class DeskNotice
{
    public int Id {get;set;} public string UserId {get;set;}=""; public int TicketId {get;set;}
    public string Message {get;set;}=""; public DateTime CreatedUtc {get;set;} public bool Read {get;set;}
    public string? DedupKey {get;set;}
}
public sealed class ActivityDb(DbContextOptions<ActivityDb> options):DbContext(options)
{
    public DbSet<DeskNotice> Notices=>Set<DeskNotice>();
    protected override void OnModelCreating(ModelBuilder b){
        b.Entity<DeskNotice>().Property(n=>n.UserId).HasMaxLength(450);
        b.Entity<DeskNotice>().Property(n=>n.DedupKey).HasMaxLength(200);
        b.Entity<DeskNotice>().HasIndex(n=>new{n.UserId,n.CreatedUtc});
        b.Entity<DeskNotice>().HasIndex(n=>n.DedupKey).IsUnique().HasFilter("DedupKey IS NOT NULL");
        b.Entity<DeskNotice>().Property(n=>n.Message).HasMaxLength(200);
    }
}
