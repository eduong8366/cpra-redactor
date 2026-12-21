using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Redactor.Domain.Audit;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;

namespace Redactor.Infrastructure.Persistence;

public sealed class RedactorDbContext(DbContextOptions<RedactorDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public const string RequestNumberSequence = "RequestNumberSequence";

    public DbSet<RecordsRequest> RecordsRequests => Set<RecordsRequest>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<DeadlineRule> DeadlineRules => Set<DeadlineRule>();

    public DbSet<Holiday> Holidays => Set<Holiday>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasSequence<long>(RequestNumberSequence).StartsAt(1).IncrementsBy(1);
        builder.ApplyConfigurationsFromAssembly(typeof(RedactorDbContext).Assembly);
    }
}
