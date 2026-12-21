using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Domain.Audit;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Audit;

public sealed class AuditReader(RedactorDbContext db, IAgencyClock clock) : IAuditReader
{
    public async Task<PagedResult<AuditEventDto>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);

        var events = db.AuditEvents.AsNoTracking();
        if (query.RequestId is { } requestId)
        {
            events = events.Where(e => e.RequestId == requestId);
        }

        if (query.DocumentId is { } documentId)
        {
            events = events.Where(e => e.DocumentId == documentId);
        }

        if (query.FromUtc is { } from)
        {
            events = events.Where(e => e.OccurredAtUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            events = events.Where(e => e.OccurredAtUtc < to);
        }

        var total = await events.CountAsync(cancellationToken);
        var items = await events
            .OrderByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new AuditEventDto(
                e.Id,
                DateTime.SpecifyKind(e.OccurredAtUtc, DateTimeKind.Utc),
                e.ActorUserId,
                db.Users.Where(u => u.Id == e.ActorUserId).Select(u => u.UserName).FirstOrDefault(),
                e.ActorRole,
                e.Action,
                e.EntityType,
                e.EntityId,
                e.RequestId,
                e.DocumentId,
                e.DetailsJson,
                e.CorrelationId,
                e.Hash))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditEventDto>(items, page, pageSize, total);
    }

    public async Task<ChainVerificationResult> VerifyChainAsync(CancellationToken cancellationToken = default)
    {
        var verifier = new AuditChainVerifier();

        // Streamed in insertion order, so memory use does not grow with the log.
        await foreach (var auditEvent in db.AuditEvents.AsNoTracking().OrderBy(e => e.Id).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (!verifier.Check(auditEvent))
            {
                break;
            }
        }

        return new ChainVerificationResult(
            verifier.IsValid,
            verifier.CheckedCount,
            verifier.FirstInvalidId,
            verifier.FailureReason,
            clock.UtcNow);
    }
}
