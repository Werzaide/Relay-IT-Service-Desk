using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Web;

var builder = WebApplication.CreateBuilder(args);
var sql = builder.Configuration.GetConnectionString("SqlServer");
builder.Services.AddDbContext<DeskDb>(o => {
    if (!string.IsNullOrWhiteSpace(sql)) o.UseSqlServer(sql);
    else o.UseSqlite(builder.Configuration.GetConnectionString("Sqlite") ?? "Data Source=servicedesk.db");
});
builder.Services.AddIdentity<AppUser, IdentityRole>(o => {
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 12;
    o.Lockout.MaxFailedAccessAttempts = 5;
}).AddEntityFrameworkStores<DeskDb>();
builder.Services.ConfigureApplicationCookie(o => {
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<KnowledgeDb>(o => {
    var sql = builder.Configuration.GetConnectionString("KnowledgeSqlServer");
    if (!string.IsNullOrWhiteSpace(sql)) o.UseSqlServer(sql);
    else o.UseSqlite(builder.Configuration.GetConnectionString("KnowledgeSqlite") ?? "Data Source=knowledge.db");
});
builder.Services.AddHttpClient<TicketAssistant>(c => c.Timeout=TimeSpan.FromSeconds(45));
builder.Services.AddScoped<DeskNotifications>();
builder.Services.AddHostedService<SlaWorker>();
builder.Services.AddDbContext<OperationsDb>(o => {
    var operationsSql = builder.Configuration.GetConnectionString("OperationsSqlServer");
    if (!string.IsNullOrWhiteSpace(operationsSql)) o.UseSqlServer(operationsSql);
    else o.UseSqlite(builder.Configuration.GetConnectionString("OperationsSqlite") ?? "Data Source=operations.db");
});
builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SameSite = SameSiteMode.Strict; o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always; });
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DeskDb>();
    await db.Database.EnsureCreatedAsync();
    var demo = app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Demo:Enabled");
    await Seed.Initialize(scope.ServiceProvider, demo);
    var operations = scope.ServiceProvider.GetRequiredService<OperationsDb>();
    await operations.Database.EnsureCreatedAsync();
    if (demo) await OperationsSeed.Initialize(scope.ServiceProvider);
    var knowledge = scope.ServiceProvider.GetRequiredService<KnowledgeDb>();
    await knowledge.Database.EnsureCreatedAsync();
    if (demo) await KnowledgeSeed.Initialize(knowledge);
}
app.UseExceptionHandler(a => a.Run(async c => { c.Response.StatusCode = 500; await c.Response.WriteAsJsonAsync(new { error = "Unexpected server error." }); }));
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.Use(async (ctx, next) => {
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self'; script-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers["Cache-Control"] = "no-store";
    await next(ctx);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) => {
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method))
    {
        try { await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx); }
        catch (AntiforgeryValidationException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = "Invalid CSRF token. Refresh the page." }); return; }
    }
    await next(ctx);
});
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/auth/csrf", (HttpContext ctx, IAntiforgery csrf) => Results.Ok(new { token = csrf.GetAndStoreTokens(ctx).RequestToken }));
app.MapPost("/api/auth/login", async (LoginInput input, SignInManager<AppUser> signIn) => {
    if (string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password)) return Results.BadRequest(new { error = "Email and password are required." });
    var result = await signIn.PasswordSignInAsync(input.Email.Trim(), input.Password, false, true);
    return result.Succeeded ? Results.Ok() : Results.Json(new { error = "Invalid credentials or account temporarily locked." }, statusCode: 401);
});
app.MapPost("/api/auth/logout", async (SignInManager<AppUser> signIn) => { await signIn.SignOutAsync(); return Results.Ok(); }).RequireAuthorization();
app.MapGet("/api/auth/me", async (HttpContext ctx, UserManager<AppUser> users) => {
    var user = await users.GetUserAsync(ctx.User);
    return user is null ? Results.Unauthorized() : Results.Ok(new { id = user.Id, email = user.Email, roles = await users.GetRolesAsync(user) });
}).RequireAuthorization();
app.MapTicketEndpoints();
app.MapOperationsEndpoints();
app.MapKnowledgeEndpoints();
app.MapReportingEndpoints();
if (app.Environment.IsDevelopment()) app.MapOpenApi().RequireAuthorization(policy=>policy.RequireRole("Admin"));
app.MapHub<DeskHub>("/hubs/desk", o => o.CloseOnAuthenticationExpiration = true).RequireAuthorization();
app.Run();
public partial class Program { }
