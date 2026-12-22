namespace Redactor.Domain.Documents;

public enum DocumentStatus
{
    /// <summary>Stored and queued for text extraction.</summary>
    Uploaded = 0,

    /// <summary>A worker is extracting text (or will retry).</summary>
    Processing = 1,

    /// <summary>Text extracted; ready for detection and review.</summary>
    ReadyForReview = 2,
    InReview = 3,
    Submitted = 4,
    Approved = 5,
    Returned = 6,
    Exported = 7,

    /// <summary>Processing gave up. <see cref="Document.FailureReason"/> says why; it can be reprocessed.</summary>
    Failed = 8,
}

/// <summary>A PDF uploaded for a records request. The file itself lives in the document store.</summary>
public sealed class Document
{
    public const int FileNameMaxLength = 255;
    public const int StorageKeyMaxLength = 200;
    public const int FailureReasonMaxLength = 500;

    private Document()
    {
    }

    public int Id { get; private set; }

    public int RequestId { get; private set; }

    /// <summary>The name the uploader gave the file, without any path. For display only.</summary>
    public string OriginalFileName { get; private set; } = string.Empty;

    /// <summary>Where the file is in the document store. Generated, never derived from the file name.</summary>
    public string StorageKey { get; private set; } = string.Empty;

    /// <summary>Lowercase hex SHA-256 of the original file.</summary>
    public string Sha256 { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public int PageCount { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>Why processing failed, in words a user can act on. Never contains document text.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>Set when AI detection did not cover every page (from S10).</summary>
    public bool AiIncomplete { get; private set; }

    public string UploadedByUserId { get; private set; } = string.Empty;

    public DateTime UploadedAtUtc { get; private set; }

    public DateTime? ProcessedAtUtc { get; private set; }

    /// <summary>The demo deletes documents and everything derived from them after this time.</summary>
    public DateTime PurgeAfterUtc { get; private set; }

#pragma warning disable CA1819 // EF Core maps the SQL rowversion column to a byte array.
    public byte[] RowVersion { get; private set; } = [];
#pragma warning restore CA1819

    public static Document Create(
        int requestId,
        string originalFileName,
        string storageKey,
        string sha256,
        long sizeBytes,
        int pageCount,
        string uploadedByUserId,
        DateTime nowUtc,
        TimeSpan retention)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(uploadedByUserId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageCount);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retention, TimeSpan.Zero);

        return new Document
        {
            RequestId = requestId,
            OriginalFileName = CleanFileName(originalFileName),
            StorageKey = storageKey,
            Sha256 = sha256,
            SizeBytes = sizeBytes,
            PageCount = pageCount,
            Status = DocumentStatus.Uploaded,
            UploadedByUserId = uploadedByUserId,
            UploadedAtUtc = nowUtc,
            PurgeAfterUtc = nowUtc + retention,
        };
    }

    /// <summary>
    /// Keeps the last path segment, removes control characters and trims to the column length.
    /// Browsers send just the name, but a crafted request can send anything.
    /// </summary>
    public static string CleanFileName(string? name)
    {
        var lastSegment = (name ?? string.Empty).Split('/', '\\').LastOrDefault() ?? string.Empty;
        var clean = new string(lastSegment.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length == 0)
        {
            return "document.pdf";
        }

        return clean.Length <= FileNameMaxLength ? clean : clean[..FileNameMaxLength];
    }

    /// <summary>
    /// A failed document, or one nobody has started reviewing (no decision recorded yet, so reprocessing loses
    /// no work). Documents extracted before rule detection existed get their suggestions this way.
    /// </summary>
    public bool CanReprocess => Status is DocumentStatus.Failed or DocumentStatus.ReadyForReview;

    /// <summary>Suggestions can be accepted or rejected: before submission, or after a supervisor returned it.</summary>
    public bool CanReview => IsOpenForReview(Status);

    public static bool IsOpenForReview(DocumentStatus status) =>
        status is DocumentStatus.ReadyForReview or DocumentStatus.InReview or DocumentStatus.Returned;

    /// <summary>
    /// The document status after a reviewer decision: the first decision starts the review. Shared with the
    /// service, which applies it with a conditional update so concurrent first decisions do not conflict.
    /// </summary>
    public static DocumentStatus StatusAfterDecision(DocumentStatus status) =>
        status == DocumentStatus.ReadyForReview ? DocumentStatus.InReview : status;

    /// <summary>A worker has picked up the extraction job (again, on a retry).</summary>
    public void StartProcessing()
    {
        if (Status is not (DocumentStatus.Uploaded or DocumentStatus.Processing))
        {
            throw new InvalidOperationException($"Document {Id} cannot be processed in status {Status}.");
        }

        Status = DocumentStatus.Processing;
    }

    public void CompleteExtraction(int pageCount, DateTime nowUtc)
    {
        if (Status != DocumentStatus.Processing)
        {
            throw new InvalidOperationException($"Document {Id} is not being processed.");
        }

        PageCount = pageCount;
        Status = DocumentStatus.ReadyForReview;
        FailureReason = null;
        ProcessedAtUtc = nowUtc;
    }

    public void Fail(string reason, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Status = DocumentStatus.Failed;
        FailureReason = reason.Length <= FailureReasonMaxLength ? reason : reason[..FailureReasonMaxLength];
        ProcessedAtUtc = nowUtc;
    }

    /// <summary>Queues a failed or not yet reviewed document for another attempt.</summary>
    public void Requeue()
    {
        if (!CanReprocess)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>
            {
                [nameof(Status)] = ["Only a document whose processing failed, or whose review has not started, can be processed again."],
            });
        }

        Status = DocumentStatus.Uploaded;
        FailureReason = null;
        ProcessedAtUtc = null;
    }
}
