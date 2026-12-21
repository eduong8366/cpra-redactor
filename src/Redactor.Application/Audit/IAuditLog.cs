namespace Redactor.Application.Audit;

/// <summary>
/// Appends to the hash-chained audit log. When called inside a database transaction the event commits
/// or rolls back with the change it describes.
/// </summary>
public interface IAuditLog
{
    Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default);
}

/// <summary>
/// What happened. Actor, time and correlation id come from the current user and clock unless set here
/// (for example on login, before the user is signed in).
/// <paramref name="Details"/> is serialized to JSON: identifiers and field names only, never document
/// text or other sensitive values.
/// </summary>
public sealed record AuditRecord(
    string Action,
    string EntityType,
    string? EntityId,
    int? RequestId = null,
    int? DocumentId = null,
    object? Details = null)
{
    public string? ActorUserId { get; init; }

    public string? ActorRole { get; init; }
}
