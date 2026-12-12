using Microsoft.AspNetCore.SignalR;
namespace ServiceDesk.Web;
public sealed class DeskHub : Hub
{
    // A generic invalidation message only; no ticket IDs, content or user data.
    public static async Task Notify(IHubContext<DeskHub> hub, string requester)
    {
        await hub.Clients.User(requester).SendAsync("Changed");
        await hub.Clients.Group("staff").SendAsync("Changed");
    }
    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Admin")==true || Context.User?.IsInRole("Agent")==true)
            await Groups.AddToGroupAsync(Context.ConnectionId,"staff");
        await base.OnConnectedAsync();
    }
}
