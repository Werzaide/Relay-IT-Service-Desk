using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
namespace ServiceDesk.Web;
public sealed record CreateUser(string? Email,string? Password,string? Role);
public sealed record RoleInput(string? Role);
public sealed record MemberInput(int? DepartmentId,int? TeamId);
public sealed record DepartmentInput(string? Name);
public sealed record TeamInput(string? Name,int DepartmentId);
public sealed record RouteInput(int? TeamId);
public sealed record AssetInput(string? Tag,string? Name,string? Type,string? Status,string? OwnerId,int? DepartmentId,string? Notes,Guid? Version);
public static class OperationsEndpoints
{
    private static readonly string[] Roles=["Admin","Agent","Requester"];
    private static readonly string[] AssetTypes=["Laptop","Desktop","Monitor","Network","Phone","License","Other"];
    private static readonly string[] AssetStatuses=["Available","Assigned","Maintenance","Retired"];
    private static IResult Error(string e)=>Results.BadRequest(new{error=e});
    private static IResult Conflict()=>Results.Conflict(new{error="Duplicate or conflicting change. Refresh and retry."});
    private static IResult IdentityError(IdentityResult r)=>Error(string.Join("; ",r.Errors.Select(e=>e.Description)));
    private static bool Valid(string? s,int max)=>!string.IsNullOrWhiteSpace(s)&&s.Trim().Length<=max;
    private static async Task<bool> Save(OperationsDb db){try{await db.SaveChangesAsync();return true;}catch(DbUpdateException){return false;}}
    public static void MapOperationsEndpoints(this WebApplication app)
    {
        var staff=app.MapGroup("/api").RequireAuthorization(p=>p.RequireRole("Admin","Agent"));
        var admin=app.MapGroup("/api/admin").RequireAuthorization(p=>p.RequireRole("Admin"));
        staff.MapGet("/organization",async(OperationsDb db)=>Results.Ok(new{departments=await db.Departments.AsNoTracking().OrderBy(x=>x.Name).ToListAsync(),teams=await db.Teams.AsNoTracking().OrderBy(x=>x.Name).ToListAsync(),memberships=await db.Memberships.AsNoTracking().ToListAsync()}));
        staff.MapGet("/directory",async(UserManager<AppUser> users)=>Results.Ok(await users.Users.OrderBy(u=>u.Email).Select(u=>new{u.Id,u.Email}).ToListAsync()));
        admin.MapGet("/users",async(UserManager<AppUser> users,OperationsDb db)=>{
            var members=await db.Memberships.AsNoTracking().ToDictionaryAsync(x=>x.UserId);
            var all=await users.Users.OrderBy(u=>u.Email).ToListAsync(); var result=new List<object>();
            foreach(var u in all){members.TryGetValue(u.Id,out var m);result.Add(new{u.Id,u.Email,roles=await users.GetRolesAsync(u),departmentId=m?.DepartmentId,teamId=m?.TeamId});}
            return Results.Ok(result);
        });
        admin.MapPost("/users",async(CreateUser input,UserManager<AppUser> users,DeskDb core)=>{
            if(!Valid(input.Email,256)||!MailAddress.TryCreate(input.Email,out var address)||address.Address!=input.Email!.Trim()||!Roles.Contains(input.Role)||string.IsNullOrEmpty(input.Password)||input.Password.Length>128) return Error("Valid email, role and password required.");
            await using var tx=await core.Database.BeginTransactionAsync();
            var u=new AppUser{UserName=address.Address,Email=address.Address};
            var r=await users.CreateAsync(u,input.Password);if(!r.Succeeded)return IdentityError(r);
            r=await users.AddToRoleAsync(u,input.Role!);if(!r.Succeeded)return IdentityError(r);
            await tx.CommitAsync();return Results.Created("/api/admin/users",new{u.Id,u.Email});
        });
        admin.MapPatch("/users/{id}/role",async(string id,RoleInput input,UserManager<AppUser> users,DeskDb core,ClaimsPrincipal principal,OperationsDb ops)=>{
            if(!Roles.Contains(input.Role))return Error("Invalid role.");
            var u=await users.FindByIdAsync(id);if(u is null)return Results.NotFound();
            if(id==users.GetUserId(principal)||await users.IsInRoleAsync(u,"Admin"))return Error("Existing administrator roles cannot be changed here.");
            if(input.Role=="Requester"&&(await core.Tickets.AnyAsync(t=>t.AssigneeId==id)||await ops.Memberships.AnyAsync(m=>m.UserId==id&&m.TeamId!=null)))return Error("Remove ticket assignments and support team membership first.");
            await using var tx=await core.Database.BeginTransactionAsync();
            var old=await users.GetRolesAsync(u);
            var r=await users.RemoveFromRolesAsync(u,old);if(!r.Succeeded)return IdentityError(r);
            r=await users.AddToRoleAsync(u,input.Role!);if(!r.Succeeded)return IdentityError(r);
            r=await users.UpdateSecurityStampAsync(u);if(!r.Succeeded)return IdentityError(r);
            await tx.CommitAsync();return Results.Ok();
        });
        admin.MapPost("/departments",async(DepartmentInput input,OperationsDb db)=>{
            if(!Valid(input.Name,80))return Error("Name required (max 80 characters).");
            var d=new Department{Name=input.Name!.Trim()};db.Departments.Add(d);
            return await Save(db)?Results.Created("/api/organization",d):Conflict();
        });
        admin.MapPost("/teams",async(TeamInput input,OperationsDb db)=>{
            if(!Valid(input.Name,80)||!await db.Departments.AnyAsync(d=>d.Id==input.DepartmentId))return Error("Valid name and department required.");
            var t=new SupportTeam{Name=input.Name!.Trim(),DepartmentId=input.DepartmentId};db.Teams.Add(t);
            return await Save(db)?Results.Created("/api/organization",t):Conflict();
        });
        admin.MapPut("/users/{id}/membership",async(string id,MemberInput input,OperationsDb db,UserManager<AppUser> users)=>{
            var u=await users.FindByIdAsync(id);if(u is null)return Results.NotFound();
            if(input.DepartmentId is int dep&&!await db.Departments.AnyAsync(d=>d.Id==dep))return Error("Invalid department.");
            if(input.TeamId is int team&&(!await db.Teams.AnyAsync(t=>t.Id==team&&t.DepartmentId==input.DepartmentId)||!(await users.IsInRoleAsync(u,"Agent")||await users.IsInRoleAsync(u,"Admin"))))return Error("Select a support team in the same department for a staff user.");
            var m=await db.Memberships.FindAsync(id);if(m is null){m=new Membership{UserId=id};db.Memberships.Add(m);}m.DepartmentId=input.DepartmentId;m.TeamId=input.TeamId;
            return await Save(db)?Results.Ok():Conflict();
        });
        staff.MapGet("/tickets/{id:int}/team",async(int id,DeskDb core,OperationsDb db)=>{
            if(!await core.Tickets.AnyAsync(t=>t.Id==id))return Results.NotFound();
            var route=await db.Routes.FindAsync(id);return Results.Ok(new{teamId=route?.TeamId});
        });
        staff.MapPut("/tickets/{id:int}/team",async(int id,RouteInput input,DeskDb core,OperationsDb db,IHubContext<DeskHub> hub)=>{
            var ticket=await core.Tickets.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id);if(ticket is null)return Results.NotFound();
            if(input.TeamId is int team&&!await db.Teams.AnyAsync(t=>t.Id==team))return Error("Invalid team.");
            var r=await db.Routes.FindAsync(id);if(input.TeamId is int tid){if(r is null)db.Routes.Add(new TicketRoute{TicketId=id,TeamId=tid});else r.TeamId=tid;}else if(r!=null)db.Routes.Remove(r);
            if(!await Save(db))return Conflict();
            await DeskHub.Notify(hub,ticket.RequesterId);return Results.Ok();
        });
        staff.MapGet("/assets",async(OperationsDb db)=>Results.Ok(await db.Assets.AsNoTracking().OrderBy(a=>a.Tag).ToListAsync()));
        staff.MapPost("/assets",async(AssetInput input,OperationsDb db,UserManager<AppUser> users,DeskNotifications notifications,ClaimsPrincipal principal)=>await WriteAsset(null,input,db,users,notifications,principal));
        staff.MapPut("/assets/{id:int}",async(int id,AssetInput input,OperationsDb db,UserManager<AppUser> users,DeskNotifications notifications,ClaimsPrincipal principal)=>await WriteAsset(id,input,db,users,notifications,principal));
    }
    private static async Task<IResult> WriteAsset(int? id,AssetInput input,OperationsDb db,UserManager<AppUser> users,DeskNotifications notifications,ClaimsPrincipal principal)
    {
        if(!Valid(input.Tag,40)||!Valid(input.Name,120)||!AssetTypes.Contains(input.Type)||!AssetStatuses.Contains(input.Status)||(input.Notes?.Length??0)>1000)return Error("Valid tag, name, type, status and notes (max 1000) required.");
        var owner=string.IsNullOrWhiteSpace(input.OwnerId)?null:input.OwnerId;
        if(owner!=null&&await users.FindByIdAsync(owner)==null)return Error("Invalid owner.");
        if((input.Status=="Assigned")!=(owner!=null))return Error("Only assigned assets may have an owner; assigned assets require one.");
        if(input.DepartmentId is int dep&&!await db.Departments.AnyAsync(d=>d.Id==dep))return Error("Invalid department.");
        var asset=id.HasValue?await db.Assets.FindAsync(id.Value):new Asset();
        if(asset is null)return Results.NotFound();
        if(id.HasValue&&asset.Version!=input.Version)return Conflict();
        var before=id.HasValue?asset.Status:"New asset";
        if(!id.HasValue)db.Assets.Add(asset);
        asset.Tag=input.Tag!.Trim().ToUpperInvariant();asset.Name=input.Name!.Trim();asset.Type=input.Type!;asset.Status=input.Status!;asset.OwnerId=owner;asset.DepartmentId=input.DepartmentId;asset.Notes=input.Notes?.Trim()??"";asset.Version=Guid.NewGuid();
        if(!await Save(db))return Conflict();
        await notifications.AssetChanged(asset,users.GetUserId(principal)!,before);
        return Results.Ok(asset);
    }
}
