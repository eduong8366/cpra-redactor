using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Redactor.Domain.Audit;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Documents;
using Redactor.Domain.Requests;
using Redactor.Domain.Suggestions;

namespace Redactor.Infrastructure.Persistence;

public sealed class RedactorDbContext(DbContextOptions<RedactorDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public const string RequestNumberSequence = "RequestNumberSequence";

    public DbSet<RecordsRequest> RecordsRequests => Set<RecordsRequest>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<DeadlineRule> DeadlineRules => Set<DeadlineRule>();

    public DbSet<Holiday> Holidays => Set<Holiday>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<DocumentText> DocumentTexts => Set<DocumentText>();

    public DbSet<DocumentPage> DocumentPages => Set<DocumentPage>();

    public DbSet<DocumentWord> DocumentWords => Set<DocumentWord>();

    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();

    public DbSet<SuggestionCategory> SuggestionCategories => Set<SuggestionCategory>();

    public DbSet<DetectionRun> DetectionRuns => Set<DetectionRun>();

    public DbSet<Suggestion> Suggestions => Set<Suggestion>();

    public DbSet<SuggestionRegion> SuggestionRegions => Set<SuggestionRegion>();

    public DbSet<Approval> Approvals => Set<Approval>();

    public DbSet<DocumentExport> DocumentExports => Set<DocumentExport>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasSequence<long>(RequestNumberSequence).StartsAt(1).IncrementsBy(1);
        builder.ApplyConfigurationsFromAssembly(typeof(RedactorDbContext).Assembly);
    }
}
