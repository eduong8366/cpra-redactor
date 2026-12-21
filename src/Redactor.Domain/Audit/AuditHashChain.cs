using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Redactor.Domain.Audit;

/// <summary>
/// SHA-256 hash chain over audit events. Each hash covers the previous hash and the event's content,
/// so editing, deleting or reordering a row breaks every later link.
/// </summary>
public static class AuditHashChain
{
    /// <summary>The previous hash of the first event.</summary>
    public static readonly string GenesisHash = new('0', 64);

    /// <summary>
    /// Hashes a canonical JSON array of the fields in a fixed order. A JSON array is unambiguous, so
    /// two different events cannot produce the same input by moving text between fields.
    /// Timestamps use 100 ns precision, matching SQL Server <c>datetime2(7)</c>.
    /// </summary>
    public static string ComputeHash(string prevHash, AuditEventContent content)
    {
        ArgumentNullException.ThrowIfNull(prevHash);
        ArgumentNullException.ThrowIfNull(content);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(1); // canonical-form version
            writer.WriteStringValue(prevHash);
            writer.WriteStringValue(content.OccurredAtUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture));
            WriteNullable(writer, content.ActorUserId);
            WriteNullable(writer, content.ActorRole);
            writer.WriteStringValue(content.Action);
            writer.WriteStringValue(content.EntityType);
            WriteNullable(writer, content.EntityId);
            WriteNullable(writer, content.RequestId);
            WriteNullable(writer, content.DocumentId);
            writer.WriteStringValue(content.DetailsJson);
            WriteNullable(writer, content.CorrelationId);
            writer.WriteEndArray();
        }

        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    private static void WriteNullable(Utf8JsonWriter writer, string? value)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }

    private static void WriteNullable(Utf8JsonWriter writer, int? value)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteNumberValue(value.Value);
        }
    }
}

/// <summary>Checks events one at a time, in insertion order, so a long log can be streamed.</summary>
public sealed class AuditChainVerifier
{
    private string _expectedPrevHash = AuditHashChain.GenesisHash;

    public long CheckedCount { get; private set; }

    public long? FirstInvalidId { get; private set; }

    public string? FailureReason { get; private set; }

    public bool IsValid => FirstInvalidId is null;

    /// <summary>Checks the next event. Returns false once the chain is broken; later events are ignored.</summary>
    public bool Check(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        if (!IsValid)
        {
            return false;
        }

        CheckedCount++;

        if (!string.Equals(auditEvent.PrevHash, _expectedPrevHash, StringComparison.Ordinal))
        {
            return Fail(auditEvent.Id, "The previous-hash link does not match the preceding event. An event may have been deleted or reordered.");
        }

        var recomputed = AuditHashChain.ComputeHash(auditEvent.PrevHash, auditEvent.ToContent());
        if (!string.Equals(auditEvent.Hash, recomputed, StringComparison.Ordinal))
        {
            return Fail(auditEvent.Id, "The stored hash does not match the event's content. The event may have been modified.");
        }

        _expectedPrevHash = auditEvent.Hash;
        return true;
    }

    private bool Fail(long id, string reason)
    {
        FirstInvalidId = id;
        FailureReason = reason;
        return false;
    }
}
