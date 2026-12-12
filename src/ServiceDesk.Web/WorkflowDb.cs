using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public sealed class TicketAttachment
{
    public int Id {get;set;} public int TicketId {get;set;} public string Name {get;set;}="";
    public byte[] Content {get;set;}=[]; public int Size {get;set;} public DateTime CreatedUtc {get;set;}
}
public sealed class InternalNote
{
    public int Id {get;set;} public int TicketId {get;set;} public string AuthorId {get;set;}="";
    public string Body {get;set;}=""; public DateTime CreatedUtc {get;set;}
}
public sealed class TicketFeedback
{
    public int TicketId {get;set;} public int Rating {get;set;} public string Comment {get;set;}="";
    public DateTime CreatedUtc {get;set;}
}
public sealed class AssignmentRule
{
    public Category Category {get;set;} public string AssigneeId {get;set;}="";
}
public sealed class WorkflowDb(DbContextOptions<WorkflowDb> options):DbContext(options)
{
    public DbSet<TicketAttachment> Attachments=>Set<TicketAttachment>();
    public DbSet<InternalNote> Notes=>Set<InternalNote>();
    public DbSet<TicketFeedback> Feedback=>Set<TicketFeedback>();
    public DbSet<AssignmentRule> Rules=>Set<AssignmentRule>();
    protected override void OnModelCreating(ModelBuilder b){
        b.Entity<TicketAttachment>().Property(a=>a.Name).HasMaxLength(120);
        b.Entity<TicketAttachment>().HasIndex(a=>a.TicketId);
        b.Entity<InternalNote>().Property(a=>a.AuthorId).HasMaxLength(450);
        b.Entity<InternalNote>().Property(a=>a.Body).HasMaxLength(2000);
        b.Entity<InternalNote>().HasIndex(a=>a.TicketId);
        b.Entity<TicketFeedback>().HasKey(f=>f.TicketId);
        b.Entity<TicketFeedback>().Property(f=>f.Comment).HasMaxLength(1000);
        b.Entity<AssignmentRule>().HasKey(r=>r.Category);
        b.Entity<AssignmentRule>().Property(r=>r.AssigneeId).HasMaxLength(450);
    }
}
