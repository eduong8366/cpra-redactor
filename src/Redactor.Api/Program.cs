using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Redactor.Api.Audit;
using Redactor.Api.Auth;
using Redactor.Api.Deadlines;
using Redactor.Api.Documents;
using Redactor.Api.Requests;
using Redactor.Api.Suggestions;
using Redactor.Api.Workflow;
using Redactor.Application.Common;
using Redactor.Infrastructure;
using Redactor.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<RedactorDbContext>("database", tags: ["ready"]);

// --- Authentication: ASP.NET Core Identity with a same-origin cookie (no tokens in browser storage) ---
builder.Services
    .AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<RedactorDbContext>()
    .AddDefaultTokenProviders();

var secureCookies = builder.Environment.IsProduction()
    ? CookieSecurePolicy.Always
    : CookieSecurePolicy.SameAsRequest;

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".Redactor.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = secureCookies;
    options.ExpireTimeSpan = TimeSpan.FromHours(1);
    options.SlidingExpiration = true;

    // An API answers with status codes; the SPA decides where to navigate.
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AntiforgeryProtection.HeaderName;
    options.Cookie.Name = ".Redactor.Antiforgery";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = secureCookies;
});

builder.Services.AddAuthorization(Policies.Configure);

// Slows password guessing on top of account lockout. Partitioned by client address.
var loginPermitsPerMinute = builder.Configuration.GetValue("Auth:LoginAttemptsPerMinute", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(Policies.LoginRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPermitsPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (app.Configuration.GetValue("Database:InitializeOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>()
        .InitializeAsync(migrate: app.Configuration.GetValue("Database:MigrateOnStartup", false));
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // Minimal APIs throw BadHttpRequestException for unbindable input in Development; answer 400 as in Production.
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseApiAntiforgery();
app.UseRateLimiter();
app.UseAuthorization();

// Liveness: the process is up. Readiness: dependencies (database, storage) are reachable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

var api = app.MapGroup("/api/v1");
api.MapGet("/ping", () => TypedResults.Ok(new { status = "ok" }))
   .WithName("Ping");
api.MapAuthEndpoints();
api.MapRequestEndpoints();
api.MapDeadlineEndpoints();
api.MapDocumentEndpoints();
api.MapSuggestionEndpoints();
api.MapWorkflowEndpoints();
api.MapAuditEndpoints();

// Unknown /api routes must return 404, not the SPA shell.
app.MapFallback("/api/{**rest}", () => TypedResults.NotFound());
app.MapFallbackToFile("index.html");

await app.RunAsync();

/// <summary>Entry point marker for WebApplicationFactory in integration tests.</summary>
public partial class Program;
