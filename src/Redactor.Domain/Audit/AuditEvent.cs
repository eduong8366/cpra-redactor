namespace Redactor.Domain.Audit;

/// <summary>
/// One append-only audit row. <see cref="DetailsJson"/> holds identifiers and field names only,
/// never document text or other sensitive values.
/// </summary>
public sealed class AuditEvent
{
    public const int ActionMaxLength = 64;
    public const int EntityTypeMaxLength = 64;
    public const int EntityIdMaxLength = 64;
    public const int CorrelationIdMaxLength = 64;
    public const int ActorRoleMaxLength = 32;

    private AuditEvent()
    {
    }

    /// <summary>Database identity. Not part of the hash, because it is assigned on insert.</summary>
    public long Id { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    public string? ActorUserId { get; private set; }

    public string? ActorRole { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public string? EntityId { get; private set; }

    public int? RequestId { get; private set; }

    public int? DocumentId { get; private set; }

    public string DetailsJson { get; private set; } = "{}";

    public string? CorrelationId { get; private set; }

    public string PrevHash { get; private set; } = string.Empty;

    public string Hash { get; private set; } = string.Empty;

    /// <summary>Creates the next event in the chain, linked to <paramref name="prevHash"/>.</summary>
    public static AuditEvent Create(AuditEventContent content, string prevHash)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(content.Action);
        ArgumentException.ThrowIfNullOrWhiteSpace(content.EntityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(prevHash);

        return new AuditEvent
        {
            OccurredAtUtc = content.OccurredAtUtc,
            ActorUserId = content.ActorUserId,
            ActorRole = content.ActorRole,
            Action = content.Action,
            EntityType = content.EntityType,
            EntityId = content.EntityId,
            RequestId = content.RequestId,
            DocumentId = content.DocumentId,
            DetailsJson = content.DetailsJson,
            CorrelationId = content.CorrelationId,
            PrevHash = prevHash,
            Hash = AuditHashChain.ComputeHash(prevHash, content),
        };
    }

    public AuditEventContent ToContent() => new(
        OccurredAtUtc,
        ActorUserId,
        ActorRole,
        Action,
        EntityType,
        EntityId,
        RequestId,
        DocumentId,
        DetailsJson,
        CorrelationId);
}

/// <summary>The hashed fields of an audit event.</summary>
public sealed record AuditEventContent(
    DateTime OccurredAtUtc,
    string? ActorUserId,
    string? ActorRole,
    string Action,
    string EntityType,
    string? EntityId,
    int? RequestId,
    int? DocumentId,
    string DetailsJson,
    string? CorrelationId);
