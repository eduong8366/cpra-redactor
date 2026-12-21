using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Application.Common;
using Redactor.Domain.Security;
using Redactor.Infrastructure.Identity;

namespace Redactor.Api.IntegrationTests.Infrastructure;

/// <summary>The API on a fresh, migrated database with the two demo users.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Test-only credentials for a throwaway database.
    public const string StaffPassword = "Test-Staff-Password-1";
    public const string SupervisorPassword = "Test-Supervisor-Password-1";

    /// <summary>
    /// The agency date the API sees: a Wednesday in January 2027, so tests cover the business-day rule and
    /// the Martin Luther King Jr. Day holiday with fixed expectations.
    /// </summary>
    public static readonly DateOnly Today = new(2027, 1, 20);

    /// <summary>The upload cap in tests: small, so size checks need no large buffers.</summary>
    public const long MaxFileBytes = 1024 * 1024;

    private string? _connectionString;

    public string ConnectionString => _connectionString ?? throw new InvalidOperationException("The fixture is not initialized.");

    /// <summary>Where this fixture's document store keeps files.</summary>
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "redactor-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>False for fixtures that run queued jobs by hand.</summary>
    protected virtual bool WorkerEnabled => true;

    protected virtual string DatabasePrefix => "RedactorTests";

    public async Task InitializeAsync()
    {
        _connectionString = await SqlServerInstance.CreateDatabaseAsync(DatabasePrefix);

        // Starting the server applies migrations and seeds users.
        _ = Server;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (_connectionString is not null)
        {
            SqlConnection.ClearAllPools();
            await SqlServerInstance.DropDatabaseAsync(_connectionString);
        }

        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Redactor", ConnectionString);
        builder.UseSetting("Database:InitializeOnStartup", "true");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("DemoUsers:Seed", "true");
        builder.UseSetting("DemoUsers:StaffPassword", StaffPassword);
        builder.UseSetting("DemoUsers:SupervisorPassword", SupervisorPassword);
        builder.UseSetting("Auth:LoginAttemptsPerMinute", "100000");
        builder.UseSetting("Storage:Provider", "FileSystem");
        builder.UseSetting("Storage:Root", StorageRoot);
        builder.UseSetting("Documents:MaxFileBytes", MaxFileBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Processing:WorkerEnabled", WorkerEnabled ? "true" : "false");
        builder.UseSetting("Processing:PollInterval", "00:00:00.250");

        builder.ConfigureTestServices(services => services.AddSingleton<IAgencyClock>(new FixedDateClock(Today)));
    }

    /// <summary>A client with its own cookie jar that behaves like the SPA (sends X-XSRF-TOKEN).</summary>
    public TestApiClient CreateApiClient() => new(Server.CreateHandler(), Server.BaseAddress);

    public async Task<TestApiClient> CreateStaffClientAsync() =>
        await SignedInAsync(DemoUsersOptions.StaffUserName, StaffPassword);

    public async Task<TestApiClient> CreateSupervisorClientAsync() =>
        await SignedInAsync(DemoUsersOptions.SupervisorUserName, SupervisorPassword);

    public async Task<TestApiClient> SignedInAsync(string email, string password)
    {
        var client = CreateApiClient();
        await client.LoginAsync(email, password);
        return client;
    }

    /// <summary>Creates an extra user, for tests that would otherwise disturb the shared demo users.</summary>
    public async Task<(string Email, string Password)> CreateUserAsync(string role = Roles.Staff)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = $"user-{Guid.NewGuid():N}@demo.test";
        const string password = "Test-Extra-Password-1";

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        (await users.CreateAsync(user, password)).Succeeded.ShouldBeTrue();
        (await users.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
        return (email, password);
    }

    public async Task<int> ExecuteSqlAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }
}

/// <summary>A fixed agency date with the real UTC time, so cookies and lockouts behave normally.</summary>
internal sealed class FixedDateClock(DateOnly today) : IAgencyClock
{
    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly Today => today;
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
