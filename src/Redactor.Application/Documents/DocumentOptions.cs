namespace Redactor.Application.Documents;

/// <summary>Upload caps and retention (section <c>Documents</c>). The demo defaults keep costs and risk small.</summary>
public sealed class DocumentOptions
{
    public const string SectionName = "Documents";

    public long MaxFileBytes { get; set; } = 10 * 1024 * 1024;

    public int MaxPages { get; set; } = 30;

    /// <summary>Documents and everything derived from them are deleted this long after upload.</summary>
    public int RetentionDays { get; set; } = 7;
}

/// <summary>The background worker (section <c>Processing</c>).</summary>
public sealed class ProcessingOptions
{
    public const string SectionName = "Processing";

    public bool WorkerEnabled { get; set; } = true;

    /// <summary>How often the worker looks for due jobs when it has not been signalled.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a claimed job stays locked before another worker may take it over.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(5);

    public int MaxAttempts { get; set; } = 3;

    /// <summary>How often expired documents are purged.</summary>
    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromHours(1);
}
