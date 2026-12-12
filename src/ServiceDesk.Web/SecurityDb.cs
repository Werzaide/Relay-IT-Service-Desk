using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class AuditRecord
{
    public long Id {get;set;}
    public DateTime CreatedUtc {get;set;}
    public string ActorId {get;set;}="";
    public string Operation {get;set;}="";
    public string Target {get;set;}="";
    public int StatusCode {get;set;}
    public string TraceId {get;set;}="";
}
public sealed class EmailDelivery
{
    public int NoticeId {get;set;}
    public string State {get;set;}="Pending";
    public int Attempts {get;set;}
    public DateTime? NextAttemptUtc {get;set;}
    public DateTime UpdatedUtc {get;set;}
}
public sealed class SecurityDb(DbContextOptions<SecurityDb> options):DbContext(options)
{
    public DbSet<AuditRecord> Audit=>Set<AuditRecord>();
    public DbSet<EmailDelivery> Deliveries=>Set<EmailDelivery>();
    protected override void OnModelCreating(ModelBuilder b){
        b.Entity<AuditRecord>().Property(a=>a.ActorId).HasMaxLength(450);
        b.Entity<AuditRecord>().Property(a=>a.Operation).HasMaxLength(200);
        b.Entity<AuditRecord>().Property(a=>a.Target).HasMaxLength(100);
        b.Entity<AuditRecord>().Property(a=>a.TraceId).HasMaxLength(100);
        b.Entity<AuditRecord>().HasIndex(a=>a.CreatedUtc);
        b.Entity<EmailDelivery>().HasKey(d=>d.NoticeId);
        b.Entity<EmailDelivery>().Property(d=>d.State).HasMaxLength(20);
        b.Entity<EmailDelivery>().HasIndex(d=>d.State);
    }
}
