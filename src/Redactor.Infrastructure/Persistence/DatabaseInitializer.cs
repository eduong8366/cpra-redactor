using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Redactor.Domain.Security;
using Redactor.Infrastructure.Identity;

namespace Redactor.Infrastructure.Persistence;

/// <summary>Applies migrations and seeds roles and, when configured, the demo users.</summary>
public sealed partial class DatabaseInitializer(
    RedactorDbContext db,
    RoleManager<IdentityRole> roleManager,
    UserManager<IdentityUser> userManager,
    IOptions<DemoUsersOptions> demoUsers,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(bool migrate, CancellationToken cancellationToken = default)
    {
        if (migrate)
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Check(await roleManager.CreateAsync(new IdentityRole(role)), role);
            }
        }

        var options = demoUsers.Value;
        if (!options.Seed)
        {
            return;
        }

        await EnsureUserAsync(DemoUsersOptions.StaffUserName, options.StaffPassword, Roles.Staff);
        await EnsureUserAsync(DemoUsersOptions.SupervisorUserName, options.SupervisorPassword, Roles.Supervisor);
    }

    private async Task EnsureUserAsync(string userName, string? password, string role)
    {
        if (string.IsNullOrEmpty(password))
        {
            LogDemoUserSkipped(logger, userName);
            return;
        }

        var user = await userManager.FindByNameAsync(userName);
        if (user is null)
        {
            user = new IdentityUser { UserName = userName, Email = userName, EmailConfirmed = true };
            Check(await userManager.CreateAsync(user, password), userName);
            LogDemoUserCreated(logger, userName, role);
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            Check(await userManager.AddToRoleAsync(user, role), userName);
        }
    }

    private static void Check(IdentityResult result, string subject)
    {
        if (!result.Succeeded)
        {
            var codes = string.Join(", ", result.Errors.Select(e => e.Code));
            throw new InvalidOperationException($"Seeding '{subject}' failed: {codes}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo user {UserName} was not seeded because no password is configured.")]
    private static partial void LogDemoUserSkipped(ILogger logger, string userName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created demo user {UserName} with role {Role}.")]
    private static partial void LogDemoUserCreated(ILogger logger, string userName, string role);
}
