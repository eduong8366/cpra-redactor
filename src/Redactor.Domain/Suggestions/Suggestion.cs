namespace Redactor.Domain.Suggestions;

public enum DetectionRunKind
{
    Rules = 0,
    Llm = 1,
}

/// <summary>One pass of a detector over a document: which detector and version, and what it produced.</summary>
public sealed class DetectionRun
{
    public const int VersionMaxLength = 50;

    private DetectionRun()
    {
    }

    public long Id { get; private set; }

    public int DocumentId { get; private set; }

    public DetectionRunKind Kind { get; private set; }

    /// <summary>The rule set (such as <c>rules-1</c>) or, from S10, the prompt version.</summary>
    public string Version { get; private set; } = string.Empty;

    public DateTime StartedAtUtc { get; private set; }

    public DateTime CompletedAtUtc { get; private set; }

    public int SuggestionCount { get; private set; }

    public static DetectionRun CompletedRules(int documentId, string version, int suggestionCount, DateTime startedAtUtc, DateTime completedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentOutOfRangeException.ThrowIfNegative(suggestionCount);
        return new DetectionRun
        {
            DocumentId = documentId,
            Kind = DetectionRunKind.Rules,
            Version = version,
            SuggestionCount = suggestionCount,
            StartedAtUtc = startedAtUtc,
            CompletedAtUtc = completedAtUtc,
        };
    }
}

public enum SuggestionSource
{
    Rule = 0,
    Llm = 1,
    Manual = 2,
}

public enum SuggestionStatus
{
    Pending = 0,
    Accepted = 1,
    Rejected = 2,
}

public enum ManualKind
{
    /// <summary>Selected in the extracted text.</summary>
    Text = 0,

    /// <summary>A box drawn on a page image.</summary>
    Area = 1,
}

/// <summary>A range of the document's canonical text, <c>[Start, End)</c>.</summary>
public readonly record struct TextSpan(int Start, int End);

/// <summary>
/// A proposed redaction. Stores offsets into the document's canonical text, never the text itself, which
/// stays in one place (the document's text row) and is purged with it.
/// </summary>
public sealed class Suggestion
{
    public const int ReasonMaxLength = 300;
    public const int DetectorMaxLength = 100;
    public const int CategoryMaxLength = 32;
    public const string ManualTextDetector = "manual:text";
    public const string ManualAreaDetector = "manual:area";

    private readonly List<SuggestionRegion> regions = [];

    private Suggestion()
    {
    }

    public long Id { get; private set; }

    public int DocumentId { get; private set; }

    /// <summary>Null for a manual redaction (S8).</summary>
    public long? DetectionRunId { get; private set; }

    public SuggestionSource Source { get; private set; }

    public string CategoryCode { get; private set; } = string.Empty;

    /// <summary>Start of the first segment.</summary>
    public int CharStart { get; private set; }

    /// <summary>End of the last segment.</summary>
    public int CharEnd { get; private set; }

    /// <summary>
    /// The ranges that hold the value: one, or more when running headers and footers interrupt a value that
    /// continues on the next page. The text between them is not part of the suggestion. Empty only for a
    /// manual box drawn over something that is not text.
    /// </summary>
    public IReadOnlyList<TextSpan> Segments { get; private set; } = [];

    /// <summary>Which detector (or detectors, joined by '+') flagged it, such as <c>rule:phone</c>.</summary>
    public string? DetectorId { get; private set; }

    /// <summary>Why it was flagged. Written by the detector; never quotes the document.</summary>
    public string Reason { get; private set; } = string.Empty;

    public double? Confidence { get; private set; }

    public SuggestionStatus Status { get; private set; }

    public string? DecidedByUserId { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

#pragma warning disable CA1819 // EF Core maps the SQL rowversion column to a byte array.
    public byte[] RowVersion { get; private set; } = [];
#pragma warning restore CA1819

    /// <summary>Rectangles on the pages, one per line the value touches.</summary>
    public IReadOnlyList<SuggestionRegion> Regions => regions;

    public static Suggestion FromDetector(
        int documentId,
        long detectionRunId,
        SuggestionSource source,
        string categoryCode,
        IReadOnlyList<TextSpan> segments,
        string detectorId,
        string reason,
        double confidence,
        IEnumerable<SuggestionRegion> regions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(regions);
        if (segments.Count == 0 || segments.Any(s => s.Start < 0 || s.End <= s.Start) || segments.Zip(segments.Skip(1)).Any(p => p.Second.Start < p.First.End))
        {
            throw new ArgumentException("Segments must be non-empty, ordered and non-overlapping ranges.", nameof(segments));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(confidence, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(confidence, 1);

        var suggestion = new Suggestion
        {
            DocumentId = documentId,
            DetectionRunId = detectionRunId,
            Source = source,
            CategoryCode = categoryCode,
            CharStart = segments[0].Start,
            CharEnd = segments[^1].End,
            Segments = segments.ToList(),
            DetectorId = Truncate(detectorId, DetectorMaxLength),
            Reason = Truncate(reason, ReasonMaxLength)!,
            Confidence = confidence,
            Status = SuggestionStatus.Pending,
        };
        suggestion.regions.AddRange(regions);
        return suggestion;
    }

    /// <summary>
    /// A redaction a reviewer added by hand: a text selection, or a box drawn on a page. It is accepted at
    /// once, by the reviewer who added it. A box over a picture or a signature holds no text: it then has no
    /// segments, starts and ends at <paramref name="anchor"/> (the page's first offset, for ordering) and is
    /// redacted by its region alone.
    /// </summary>
    public static Suggestion Manual(
        int documentId,
        string categoryCode,
        IReadOnlyList<TextSpan> segments,
        int anchor,
        ManualKind kind,
        IEnumerable<SuggestionRegion> regions,
        string userId,
        DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of manual redaction.");
        }

        if (segments.Any(s => s.Start < 0 || s.End <= s.Start) || segments.Zip(segments.Skip(1)).Any(p => p.Second.Start < p.First.End))
        {
            throw new ArgumentException("Segments must be ordered and non-overlapping ranges.", nameof(segments));
        }

        if (kind == ManualKind.Text && segments.Count == 0)
        {
            throw new ArgumentException("A text selection needs at least one segment.", nameof(segments));
        }

        var regionList = regions.ToList();
        if (regionList.Count == 0)
        {
            throw new ArgumentException("A manual redaction needs at least one region.", nameof(regions));
        }

        var suggestion = new Suggestion
        {
            DocumentId = documentId,
            DetectionRunId = null,
            Source = SuggestionSource.Manual,
            CategoryCode = categoryCode,
            CharStart = segments.Count > 0 ? segments[0].Start : anchor,
            CharEnd = segments.Count > 0 ? segments[^1].End : anchor,
            Segments = segments.ToList(),
            DetectorId = kind == ManualKind.Text ? ManualTextDetector : ManualAreaDetector,
            Reason = kind == ManualKind.Text ? "Selected in the text by a reviewer." : "Box drawn on the page by a reviewer.",
            Confidence = null,
            Status = SuggestionStatus.Accepted,
            DecidedByUserId = userId,
            DecidedAtUtc = nowUtc,
        };
        suggestion.regions.AddRange(regionList);
        return suggestion;
    }

    /// <summary>Only manual redactions can be removed; a detector's suggestion is rejected instead, so its history stays.</summary>
    public bool CanRemove => Source == SuggestionSource.Manual;

    /// <summary>
    /// Records a reviewer's decision. Pending undoes an earlier decision and clears who made it (the audit log
    /// keeps the history). Returns false when the status is already the requested one.
    /// </summary>
    public bool Decide(SuggestionStatus status, string userId, DateTime nowUtc)
    {
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown suggestion status.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (status == Status)
        {
            return false;
        }

        Status = status;
        var decided = status != SuggestionStatus.Pending;
        DecidedByUserId = decided ? userId : null;
        DecidedAtUtc = decided ? nowUtc : null;
        return true;
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}

/// <summary>A rectangle in PDF user space (points, origin at the bottom left, before page rotation).</summary>
public sealed class SuggestionRegion
{
    public long Id { get; init; }

    public long SuggestionId { get; init; }

    public int PageNumber { get; init; }

    public double X0 { get; init; }

    public double Y0 { get; init; }

    public double X1 { get; init; }

    public double Y1 { get; init; }
}

public enum CategoryLayer
{
    /// <summary>Found by rules and, from S10, by the AI detector.</summary>
    Both = 0,

    /// <summary>Only the AI detector looks for it.</summary>
    Llm = 1,
}

/// <summary>A row of the category lookup table that suggestions refer to.</summary>
public sealed class SuggestionCategory
{
    public const int DisplayNameMaxLength = 100;

    public string Code { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public CategoryLayer Layer { get; init; }
}
