using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public static class Seed
{
    public static async Task Initialize(IServiceProvider sp, bool demo)
    {
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        foreach (var role in new[] { "Admin", "Agent", "Requester" })
            if (!await roles.RoleExistsAsync(role)) Check(await roles.CreateAsync(new IdentityRole(role)));
        if (!demo) return;
        async Task<AppUser> User(string name, string role)
        {
            var email = name + "@desk.local";
            var user = await users.FindByEmailAsync(email);
            if (user is null) { user = new AppUser { UserName = email, Email = email }; Check(await users.CreateAsync(user, "DemoOnly!2026")); }
            if (!await users.IsInRoleAsync(user, role)) Check(await users.AddToRoleAsync(user, role));
            return user;
        }
        var admin = await User("admin", "Admin");
        var agent = await User("agent", "Agent");
        var requester = await User("requester", "Requester");
        var db = sp.GetRequiredService<DeskDb>();
        if (await db.Tickets.AnyAsync()) return;
        var now = DateTime.UtcNow;
        foreach (var (title, desc, cat, prio, status, age) in new (string,string,Category,Priority,TicketStatus,int)[] {
            ("VPN connection fails", "VPN disconnects when connecting from home.", Category.Network, Priority.High, TicketStatus.InProgress, 2),
            ("New employee account", "Create access for a new team member.", Category.Access, Priority.Medium, TicketStatus.Open, 1),
            ("Laptop battery issue", "Battery drains rapidly even while idle.", Category.Hardware, Priority.Low, TicketStatus.Resolved, 8),
            ("Shared drive unavailable", "Team cannot access shared files.", Category.Network, Priority.Critical, TicketStatus.Open, 3) })
        {
            var created = now.AddHours(-age);
            db.Tickets.Add(new Ticket { Title=title, Description=desc, Category=cat, Priority=prio, Status=status, RequesterId=requester.Id, AssigneeId=status==TicketStatus.Open?null:agent.Id, CreatedUtc=created, UpdatedUtc=created, DueUtc=TicketRules.Deadline(created,prio), Events=[new(){ActorId=requester.Id,Action="Demo ticket created",CreatedUtc=created}] });
        }
        await db.SaveChangesAsync();
    }
    public static async Task BootstrapProduction(IServiceProvider sp,IConfiguration config)
    {
        var users=sp.GetRequiredService<UserManager<AppUser>>();
        foreach(var email in new[]{"admin@desk.local","agent@desk.local","requester@desk.local"})
            if(await users.FindByEmailAsync(email)!=null) throw new InvalidOperationException("Demo accounts are not allowed in production. Use a separate production database.");
        if((await users.GetUsersInRoleAsync("Admin")).Count>0)return;
        var emailValue=config["Bootstrap:AdminEmail"];
        var password=config["Bootstrap:AdminPassword"];
        if(!System.Net.Mail.MailAddress.TryCreate(emailValue,out var address)||string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("First production startup requires Bootstrap__AdminEmail and Bootstrap__AdminPassword.");
        if(address.Address.EndsWith("@desk.local",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Use a non-demo administrator address.");
        var db=sp.GetRequiredService<DeskDb>();
        await using var tx=await db.Database.BeginTransactionAsync();
        if(await users.FindByEmailAsync(address.Address)!=null)throw new InvalidOperationException("Bootstrap email already exists without an administrator role.");
        var admin=new AppUser{UserName=address.Address,Email=address.Address};
        Check(await users.CreateAsync(admin,password));
        Check(await users.AddToRoleAsync(admin,"Admin"));
        await tx.CommitAsync();
    }
    private static void Check(IdentityResult r) { if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ",r.Errors.Select(e=>e.Description))); }
}
