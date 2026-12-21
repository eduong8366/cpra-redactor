using Redactor.Application.Common;

namespace Redactor.Application.Audit;

public interface IAuditReader
{
    Task<PagedResult<AuditEventDto>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default);

    Task<ChainVerificationResult> VerifyChainAsync(CancellationToken cancellationToken = default);
}

public sealed record AuditQuery(
    int? RequestId = null,
    int? DocumentId = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int? Page = null,
    int? PageSize = null);

public sealed record AuditEventDto(
    long Id,
    DateTime OccurredAtUtc,
    string? ActorUserId,
    string? ActorUserName,
    string? ActorRole,
    string Action,
    string EntityType,
    string? EntityId,
    int? RequestId,
    int? DocumentId,
    string DetailsJson,
    string? CorrelationId,
    string Hash);

public sealed record ChainVerificationResult(
    bool IsValid,
    long CheckedCount,
    long? FirstInvalidId,
    string? Reason,
    DateTime VerifiedAtUtc);
