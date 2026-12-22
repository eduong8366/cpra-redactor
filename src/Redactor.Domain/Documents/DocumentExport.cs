namespace Redactor.Domain.Documents;

/// <summary>
/// One attempt to produce the release copy of an approved document. The file is stored only when every
/// verification check passed; a failed attempt keeps its report (what failed, never the values) and no file.
/// </summary>
public sealed class DocumentExport
{
    public const int StorageKeyMaxLength = Document.StorageKeyMaxLength;
    public const int EngineMaxLength = 100;

    private DocumentExport()
    {
    }

    public long Id { get; private set; }

    public int DocumentId { get; private set; }

    /// <summary>The approval this export was made under.</summary>
    public long ApprovalId { get; private set; }

    /// <summary>Null when verification failed: nothing that might leak is kept.</summary>
    public string? StorageKey { get; private set; }

    /// <summary>Lowercase hex SHA-256 of the stored file.</summary>
    public string? Sha256 { get; private set; }

    public long? SizeBytes { get; private set; }

    /// <summary>How many boxes were redacted.</summary>
    public int RedactionCount { get; private set; }

    /// <summary>The redaction engine and its version.</summary>
    public string Engine { get; private set; } = string.Empty;

    public bool VerificationPassed { get; private set; }

    /// <summary>The verification report as JSON. Counts, pages and suggestion ids only.</summary>
    public string VerificationReportJson { get; private set; } = "{}";

    public string CreatedByUserId { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public static DocumentExport Passed(
        int documentId,
        long approvalId,
        string storageKey,
        string sha256,
        long sizeBytes,
        int redactionCount,
        string engine,
        string reportJson,
        string userId,
        DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        var export = Create(documentId, approvalId, redactionCount, engine, reportJson, userId, nowUtc);
        export.StorageKey = storageKey;
        export.Sha256 = sha256;
        export.SizeBytes = sizeBytes;
        export.VerificationPassed = true;
        return export;
    }

    public static DocumentExport Failed(int documentId, long approvalId, int redactionCount, string engine, string reportJson, string userId, DateTime nowUtc) =>
        Create(documentId, approvalId, redactionCount, engine, reportJson, userId, nowUtc);

    private static DocumentExport Create(int documentId, long approvalId, int redactionCount, string engine, string reportJson, string userId, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engine);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentOutOfRangeException.ThrowIfNegative(redactionCount);
        return new DocumentExport
        {
            DocumentId = documentId,
            ApprovalId = approvalId,
            RedactionCount = redactionCount,
            Engine = engine.Length <= EngineMaxLength ? engine : engine[..EngineMaxLength],
            VerificationReportJson = reportJson,
            CreatedByUserId = userId,
            CreatedAtUtc = nowUtc,
        };
    }
}
