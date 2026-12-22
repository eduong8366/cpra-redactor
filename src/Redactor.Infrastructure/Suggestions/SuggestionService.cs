using Microsoft.EntityFrameworkCore;
using Redactor.Application.Common;
using Redactor.Application.Suggestions;
using Redactor.Domain.Documents;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Suggestions;

public sealed class SuggestionService(RedactorDbContext db) : ISuggestionService
{
    public async Task<Result<SuggestionListDto>> ListForDocumentAsync(int documentId, CancellationToken cancellationToken = default)
    {
        var status = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(d => (DocumentStatus?)d.Status)
            .FirstOrDefaultAsync(cancellationToken);
        if (status is null)
        {
            return Result.NotFound<SuggestionListDto>();
        }

        if (status is DocumentStatus.Uploaded or DocumentStatus.Processing or DocumentStatus.Failed)
        {
            return status == DocumentStatus.Failed
                ? Result.Conflict<SuggestionListDto>("No suggestions", "Processing failed, so the document was not checked.")
                : Result.Conflict<SuggestionListDto>("Suggestions are not ready yet", "The document is still being processed. Try again in a moment.");
        }

        var runs = await db.DetectionRuns.AsNoTracking()
            .Where(r => r.DocumentId == documentId)
            .OrderBy(r => r.Id)
            .Select(r => new DetectionRunDto(r.Id, r.Kind, r.Version, r.StartedAtUtc, r.CompletedAtUtc, r.SuggestionCount))
            .ToListAsync(cancellationToken);

        var names = await db.SuggestionCategories.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.DisplayName, cancellationToken);

        var suggestions = await db.Suggestions.AsNoTracking()
            .Include(s => s.Regions)
            .Where(s => s.DocumentId == documentId)
            .OrderBy(s => s.CharStart)
            .ThenBy(s => s.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return Result.Ok(new SuggestionListDto(
            documentId,
            runs.Select(r => r with
            {
                StartedAtUtc = DateTime.SpecifyKind(r.StartedAtUtc, DateTimeKind.Utc),
                CompletedAtUtc = DateTime.SpecifyKind(r.CompletedAtUtc, DateTimeKind.Utc),
            }).ToList(),
            suggestions.Select(s => new SuggestionDto(
                s.Id,
                s.CategoryCode,
                names.GetValueOrDefault(s.CategoryCode, s.CategoryCode),
                s.Source,
                s.DetectorId,
                s.CharStart,
                s.CharEnd,
                s.Segments,
                s.Reason,
                s.Confidence,
                s.Status,
                s.Regions
                    .OrderBy(r => r.Id)
                    .Select(r => new SuggestionRegionDto(r.PageNumber, r.X0, r.Y0, r.X1, r.Y1))
                    .ToList())).ToList()));
    }
}
