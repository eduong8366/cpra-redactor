using Redactor.Application.Common;
using Redactor.Domain.Suggestions;

namespace Redactor.Application.Suggestions;

public interface ISuggestionService
{
    /// <summary>
    /// The document's detection runs and suggestions, in text order. NotFound when the document does not exist;
    /// Conflict while its text has not been extracted (detection runs with extraction).
    /// </summary>
    Task<Result<SuggestionListDto>> ListForDocumentAsync(int documentId, CancellationToken cancellationToken = default);
}

public sealed record SuggestionListDto(int DocumentId, IReadOnlyList<DetectionRunDto> Runs, IReadOnlyList<SuggestionDto> Suggestions);

public sealed record DetectionRunDto(long Id, DetectionRunKind Kind, string Version, DateTime StartedAtUtc, DateTime CompletedAtUtc, int SuggestionCount);

/// <summary>
/// A suggestion without its text: the client reads the text from the document's text endpoint by offset, so
/// sensitive values are served from one place only.
/// </summary>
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
    IReadOnlyList<SuggestionRegionDto> Regions);

/// <summary>PDF points, origin at the bottom left of the page, before rotation.</summary>
public sealed record SuggestionRegionDto(int PageNumber, double X0, double Y0, double X1, double Y1);
