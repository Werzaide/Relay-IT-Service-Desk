using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;

namespace ServiceDesk.Web;
public sealed class AppUser : IdentityUser { }
public sealed class Ticket
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public Category Category { get; set; }
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; }
    public string RequesterId { get; set; } = "";
    public AppUser Requester { get; set; } = null!;
    public string? AssigneeId { get; set; }
    public AppUser? Assignee { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public DateTime DueUtc { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
    public List<TicketComment> Comments { get; set; } = [];
    public List<TicketEvent> Events { get; set; } = [];
}
public sealed class TicketComment
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public string AuthorId { get; set; } = "";
    public AppUser Author { get; set; } = null!;
    public string Body { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
}
public sealed class TicketEvent
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public string ActorId { get; set; } = "";
    public AppUser Actor { get; set; } = null!;
    public string Action { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
}
public sealed class DeskDb(DbContextOptions<DeskDb> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        var t = b.Entity<Ticket>();
        t.Property(x => x.Title).HasMaxLength(120);
        t.Property(x => x.Description).HasMaxLength(4000);
        t.Property(x => x.Version).IsConcurrencyToken();
        t.HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        t.HasIndex(x => new { x.RequesterId, x.Status });
        t.HasIndex(x => new { x.AssigneeId, x.Status });
        b.Entity<TicketComment>().Property(x => x.Body).HasMaxLength(2000);
        b.Entity<TicketComment>().HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TicketEvent>().Property(x => x.Action).HasMaxLength(500);
        b.Entity<TicketEvent>().HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed record LoginInput(string? Email, string? Password);
public sealed record NewTicket(string? Title, string? Description, Category Category, Priority Priority);
public sealed record UpdateTicket(Guid Version, TicketStatus Status, Priority Priority, string? AssigneeId);
public sealed record NewComment(string? Body);
