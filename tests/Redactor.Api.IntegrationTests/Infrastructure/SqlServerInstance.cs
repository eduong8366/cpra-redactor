using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Redactor.Api.IntegrationTests.Infrastructure;

/// <summary>
/// One SQL Server for the whole test run; each fixture gets its own database on it.
/// <list type="bullet">
/// <item><c>REDACTOR_TEST_SQL</c> set to a connection string: that server.</item>
/// <item><c>REDACTOR_TEST_SQL=container</c>, or unset on Linux and macOS (CI): a Testcontainers SQL Server.</item>
/// <item>Unset on Windows: LocalDB.</item>
/// </list>
/// </summary>
internal static class SqlServerInstance
{
    public const string ServerEnvironmentVariable = "REDACTOR_TEST_SQL";

    private const string LocalDb = @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string? _serverConnectionString;
    private static MsSqlContainer? _container;

    public static async Task<string> CreateDatabaseAsync(string prefix)
    {
        var server = await GetServerConnectionStringAsync();
        return new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = $"{prefix}_{Guid.NewGuid():N}",
            TrustServerCertificate = true,
        }.ConnectionString;
    }

    public static async Task DropDatabaseAsync(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        builder.InitialCatalog = "master";

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            IF DB_ID(N'{database}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{database}];
            END
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> GetServerConnectionStringAsync()
    {
        if (_serverConnectionString is not null)
        {
            return _serverConnectionString;
        }

        await Gate.WaitAsync();
        try
        {
            if (_serverConnectionString is null)
            {
                var configured = Environment.GetEnvironmentVariable(ServerEnvironmentVariable);
                if (!string.IsNullOrWhiteSpace(configured) && !configured.Equals("container", StringComparison.OrdinalIgnoreCase))
                {
                    _serverConnectionString = configured;
                }
                else if (configured is null && OperatingSystem.IsWindows())
                {
                    // Windows development machines without Docker: SQL Server Express LocalDB.
                    _serverConnectionString = LocalDb;
                }
                else
                {
                    // The container is removed by Testcontainers' resource reaper when the test run ends.
                    _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
                    await _container.StartAsync();
                    _serverConnectionString = _container.GetConnectionString();
                }
            }

            return _serverConnectionString;
        }
        finally
        {
            Gate.Release();
        }
    }
}
