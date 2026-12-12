using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed class Department { public int Id {get;set;} public string Name {get;set;}=""; }
public sealed class SupportTeam { public int Id {get;set;} public string Name {get;set;}=""; public int DepartmentId {get;set;} }
public sealed class Membership { public string UserId {get;set;}=""; public int? DepartmentId {get;set;} public int? TeamId {get;set;} }
public sealed class TicketRoute { public int TicketId {get;set;} public int TeamId {get;set;} }
public sealed class OperationsDb(DbContextOptions<OperationsDb> options):DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<SupportTeam> Teams => Set<SupportTeam>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<TicketRoute> Routes => Set<TicketRoute>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Department>().Property(x=>x.Name).HasMaxLength(80);
        b.Entity<Department>().HasIndex(x=>x.Name).IsUnique();
        b.Entity<SupportTeam>().Property(x=>x.Name).HasMaxLength(80);
        b.Entity<SupportTeam>().HasIndex(x=>new{x.DepartmentId,x.Name}).IsUnique();
        b.Entity<SupportTeam>().HasOne<Department>().WithMany().HasForeignKey(x=>x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Membership>().HasKey(x=>x.UserId);
        b.Entity<Membership>().HasOne<Department>().WithMany().HasForeignKey(x=>x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Membership>().HasOne<SupportTeam>().WithMany().HasForeignKey(x=>x.TeamId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TicketRoute>().HasKey(x=>x.TicketId);
        b.Entity<TicketRoute>().HasOne<SupportTeam>().WithMany().HasForeignKey(x=>x.TeamId).OnDelete(DeleteBehavior.Restrict);
    }
}
public static class OperationsSeed
{
    public static async Task Initialize(IServiceProvider sp)
    {
        var db=sp.GetRequiredService<OperationsDb>();
        if(await db.Departments.AnyAsync()) return;
        var it=new Department{Name="IT Operations"}; var hr=new Department{Name="People & HR"};
        db.Departments.AddRange(it,hr); await db.SaveChangesAsync();
        var team=new SupportTeam{Name="Service Desk",DepartmentId=it.Id};
        db.Teams.AddRange(team,new SupportTeam{Name="Infrastructure",DepartmentId=it.Id}); await db.SaveChangesAsync();
        var users=sp.GetRequiredService<UserManager<AppUser>>();
        var agent=await users.FindByEmailAsync("agent@desk.local"); var requester=await users.FindByEmailAsync("requester@desk.local");
        if(agent!=null) db.Memberships.Add(new Membership{UserId=agent.Id,DepartmentId=it.Id,TeamId=team.Id});
        if(requester!=null) db.Memberships.Add(new Membership{UserId=requester.Id,DepartmentId=hr.Id});
        await db.SaveChangesAsync();
    }
}
