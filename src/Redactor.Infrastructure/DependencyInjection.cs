using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Deadlines;
using Redactor.Application.Requests;
using Redactor.Infrastructure.Audit;
using Redactor.Infrastructure.Common;
using Redactor.Infrastructure.Deadlines;
using Redactor.Infrastructure.Identity;
using Redactor.Infrastructure.Persistence;
using Redactor.Infrastructure.Requests;

namespace Redactor.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Redactor";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. See README: Run locally.");

        // No EnableRetryOnFailure yet: it requires wrapping the explicit transactions used by the audit log
        // in an execution strategy. Revisit for Azure SQL in S12.
        services.AddDbContext<RedactorDbContext>(options => options.UseSqlServer(connectionString));

        var timeZoneId = configuration["Agency:TimeZone"] ?? "America/Los_Angeles";
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IAgencyClock>(sp =>
            new AgencyClock(sp.GetRequiredService<TimeProvider>(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)));

        services.Configure<DemoUsersOptions>(configuration.GetSection(DemoUsersOptions.SectionName));
        services.AddScoped<DatabaseInitializer>();

        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAuditReader, AuditReader>();
        services.AddScoped<IDeadlineService, DeadlineService>();
        services.AddScoped<IRecordsRequestService, RecordsRequestService>();

        return services;
    }
}
