using Redactor.Application.Common;
using Redactor.Domain.Documents;
using Redactor.Domain.Suggestions;

namespace Redactor.Application.Suggestions;

public interface ISuggestionService
{
    /// <summary>
    /// The document's detection runs and suggestions, in text order. NotFound when the document does not exist;
    /// Conflict while its text has not been extracted (detection runs with extraction).
    /// </summary>
    Task<Result<SuggestionListDto>> ListForDocumentAsync(int documentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Accepts, rejects or (with Pending) undoes the decision on one suggestion. Conflict when the token is
    /// stale or the document is no longer open for review. Audited.
    /// </summary>
    Task<Result<SuggestionDecisionDto>> DecideAsync(long id, DecideSuggestionCommand command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Accepts the suggestion and every pending suggestion holding the same value in the same category.
    /// Occurrences someone has rejected stay rejected and are counted as skipped. Audited.
    /// </summary>
    Task<Result<SuggestionDecisionDto>> AcceptAllOccurrencesAsync(long id, AcceptAllOccurrencesCommand command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds redactions a reviewer marked by hand, accepted by that reviewer: one per text range, or one box
    /// on a page. A range already marked in the same category is skipped (Updated holds the new ones, Skipped
    /// counts the rest); Conflict when every range was already marked or the document is not open for review.
    /// Audited.
    /// </summary>
    Task<Result<SuggestionDecisionDto>> AddManualAsync(int documentId, AddManualRedactionCommand command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a manual redaction (a detector's suggestion is rejected instead). Conflict when the token is
    /// stale, the suggestion is not manual or the document is not open for review. Audited.
    /// </summary>
    Task<Result<SuggestionDecisionDto>> RemoveManualAsync(long id, string? rowVersion, CancellationToken cancellationToken = default);
}

/// <summary>Either <paramref name="Ranges"/> (text selections) or <paramref name="Area"/> (a box on a page), not both.</summary>
public sealed record AddManualRedactionCommand(string? Category, IReadOnlyList<TextRangeInput>? Ranges, PageAreaInput? Area)
{
    /// <summary>At most this many ranges in one call ("mark all 12 matches").</summary>
    public const int MaxRanges = 100;
}

/// <summary>Offsets into the document's canonical text, <c>[Start, End)</c>.</summary>
public sealed record TextRangeInput(int Start, int End);

/// <summary>A rectangle in PDF points, origin at the bottom left of the page, before rotation.</summary>
public sealed record PageAreaInput(int PageNumber, double X0, double Y0, double X1, double Y1);

/// <param name="RowVersion">Base64 concurrency token from the last read.</param>
public sealed record DecideSuggestionCommand(SuggestionStatus Status, string RowVersion);

/// <param name="RowVersion">Base64 concurrency token of the suggestion the reviewer acted on.</param>
public sealed record AcceptAllOccurrencesCommand(string RowVersion);

public sealed record SuggestionListDto(
    int DocumentId,
    DocumentStatus DocumentStatus,
    bool CanReview,
    ReviewProgressDto Progress,
    IReadOnlyList<DetectionRunDto> Runs,
    IReadOnlyList<SuggestionDto> Suggestions);

public sealed record ReviewProgressDto(int Total, int Pending, int Accepted, int Rejected);

/// <summary>The suggestions a decision acted on, in their new state, with the document's status and progress afterwards.</summary>
public sealed record SuggestionDecisionDto(
    IReadOnlyList<SuggestionDto> Updated,
    int Skipped,
    DocumentStatus DocumentStatus,
    ReviewProgressDto Progress);

public sealed record DetectionRunDto(long Id, DetectionRunKind Kind, string Version, DateTime StartedAtUtc, DateTime CompletedAtUtc, int SuggestionCount);

/// <summary>
/// A suggestion without its text: the client reads the text from the document's text endpoint by offset, so
/// sensitive values are served from one place only.
/// </summary>
/// <param name="OccurrenceGroupId">
/// The lowest id among the suggestions holding the same value in the same category (this one's own id when
/// the value occurs once). The server compares the values, so the client does not have to.
/// </param>
/// <param name="OccurrenceCount">How many suggestions share the group, this one included.</param>
public sealed record SuggestionDto(
    long Id,
    string Category,
    string CategoryName,
    SuggestionSource Source,
    string? DetectorId,
    int CharStart,
    int CharEnd,
    IReadOnlyList<TextSpan> Segments,
    string Reason,
    double? Confidence,
    SuggestionStatus Status,
    string? DecidedByUserName,
    DateTime? DecidedAtUtc,
    long OccurrenceGroupId,
    int OccurrenceCount,
    string RowVersion,
    IReadOnlyList<SuggestionRegionDto> Regions);

/// <summary>PDF points, origin at the bottom left of the page, before rotation.</summary>
public sealed record SuggestionRegionDto(int PageNumber, double X0, double Y0, double X1, double Y1);

public sealed record CategoryDto(string Code, string DisplayName);
