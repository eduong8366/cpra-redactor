using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Suggestions;
using Redactor.Detection;
using Redactor.Detection.Regions;
using Redactor.Detection.Text;
using Redactor.Domain.Documents;
using Redactor.Domain.Suggestions;
using Redactor.Infrastructure.Common;
using Redactor.Infrastructure.Documents;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Suggestions;

public sealed class SuggestionService(
    RedactorDbContext db,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock) : ISuggestionService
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

        var (suggestions, progress) = await ReadDocumentAsync(documentId, cancellationToken);

        return Result.Ok(new SuggestionListDto(
            documentId,
            status.Value,
            Document.IsOpenForReview(status.Value),
            progress,
            runs.Select(r => r with
            {
                StartedAtUtc = DateTime.SpecifyKind(r.StartedAtUtc, DateTimeKind.Utc),
                CompletedAtUtc = DateTime.SpecifyKind(r.CompletedAtUtc, DateTimeKind.Utc),
            }).ToList(),
            suggestions));
    }

    public async Task<Result<SuggestionDecisionDto>> DecideAsync(long id, DecideSuggestionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.IsDefined(command.Status))
        {
            return Result.Invalid<SuggestionDecisionDto>(nameof(DecideSuggestionCommand.Status), "Choose Accepted, Rejected or Pending.");
        }

        var (suggestion, document, refusal) = await LoadForDecisionAsync(id, command.RowVersion, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var from = suggestion!.Status;
        if (suggestion.Decide(command.Status, RequireUser(), clock.UtcNow))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Conflict<SuggestionDecisionDto>();
            }

            var documentStatus = await StartReviewAsync(document!, cancellationToken);

            // Ids, codes and statuses only: never the value the suggestion covers.
            await auditLog.AppendAsync(
                new AuditRecord(
                    AuditActions.SuggestionDecided,
                    AuditEntityTypes.Suggestion,
                    suggestion.Id.ToString(CultureInfo.InvariantCulture),
                    document!.RequestId,
                    suggestion.DocumentId,
                    new
                    {
                        category = suggestion.CategoryCode,
                        from = from.ToString(),
                        to = suggestion.Status.ToString(),
                        documentStatus = documentStatus != document.Status ? documentStatus.ToString() : null,
                    }),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return Result.Ok(await DecisionAsync(suggestion.DocumentId, [suggestion.Id], skipped: 0, cancellationToken));
    }

    public async Task<Result<SuggestionDecisionDto>> AcceptAllOccurrencesAsync(long id, AcceptAllOccurrencesCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (target, document, refusal) = await LoadForDecisionAsync(id, command.RowVersion, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var text = await ReadTextAsync(target!.DocumentId, cancellationToken);
        var key = KeyOf(target, text);

        // Tracked, so the target is the same instance; each row's own token guards it against a concurrent change.
        var group = (await db.Suggestions
                .Where(s => s.DocumentId == target.DocumentId && s.CategoryCode == target.CategoryCode)
                .ToListAsync(cancellationToken))
            .Where(s => KeyOf(s, text) == key)
            .OrderBy(s => s.CharStart)
            .ToList();

        // A rejection someone made on purpose is not overturned by a bulk action.
        var userId = RequireUser();
        var accepted = new List<long>();
        var skipped = 0;
        foreach (var suggestion in group)
        {
            if (suggestion.Id == target.Id || suggestion.Status == SuggestionStatus.Pending)
            {
                if (suggestion.Decide(SuggestionStatus.Accepted, userId, clock.UtcNow))
                {
                    accepted.Add(suggestion.Id);
                }
            }
            else if (suggestion.Status == SuggestionStatus.Rejected)
            {
                skipped++;
            }
        }

        if (accepted.Count > 0)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result.Conflict<SuggestionDecisionDto>();
            }

            var documentStatus = await StartReviewAsync(document!, cancellationToken);

            await auditLog.AppendAsync(
                new AuditRecord(
                    AuditActions.SuggestionAcceptedAll,
                    AuditEntityTypes.Suggestion,
                    target.Id.ToString(CultureInfo.InvariantCulture),
                    document!.RequestId,
                    target.DocumentId,
                    new
                    {
                        category = target.CategoryCode,
                        occurrences = group.Count,
                        acceptedIds = accepted,
                        skippedRejected = skipped,
                        documentStatus = documentStatus != document.Status ? documentStatus.ToString() : null,
                    }),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return Result.Ok(await DecisionAsync(target.DocumentId, group.Select(s => s.Id).ToHashSet(), skipped, cancellationToken));
    }

    public async Task<Result<SuggestionDecisionDto>> AddManualAsync(int documentId, AddManualRedactionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invalid = ValidateManual(command);
        if (invalid is not null)
        {
            return invalid;
        }

        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(d => new DocumentRef(d.Id, d.RequestId, d.Status))
            .FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return Result.NotFound<SuggestionDecisionDto>();
        }

        if (!Document.IsOpenForReview(document.Status))
        {
            return Result.Conflict<SuggestionDecisionDto>(
                "This document is not open for review",
                "Redactions can be added until the document is submitted for approval.");
        }

        var text = await db.LoadCanonicalTextAsync(documentId, cancellationToken);
        if (text is null)
        {
            return Result.Conflict<SuggestionDecisionDto>("The text is not ready", "The document has not been processed yet.");
        }

        var category = command.Category!;
        var userId = RequireUser();
        var now = clock.UtcNow;
        var layout = new TextLayout(text);
        var candidates = new List<Suggestion>();

        if (command.Area is { } area)
        {
            var page = text.Pages.FirstOrDefault(p => p.PageNumber == area.PageNumber);
            if (page is null)
            {
                return Result.Invalid<SuggestionDecisionDto>("area.pageNumber", $"The document has {text.Pages.Count} pages.");
            }

            // Clamped to the page, so a box dragged past the edge still covers what the reviewer saw.
            var box = new BoundingBox(
                Math.Clamp(Math.Min(area.X0, area.X1), 0, page.Width),
                Math.Clamp(Math.Min(area.Y0, area.Y1), 0, page.Height),
                Math.Clamp(Math.Max(area.X0, area.X1), 0, page.Width),
                Math.Clamp(Math.Max(area.Y0, area.Y1), 0, page.Height));
            if (box.Width < MinAreaPoints || box.Height < MinAreaPoints)
            {
                return Result.Invalid<SuggestionDecisionDto>("area", "The box is too small. Draw a box at least as tall as a line of text.");
            }

            var segments = ManualSelection.FromArea(text, page.PageNumber, box).Select(r => new TextSpan(r.Start, r.End)).ToList();
            candidates.Add(Suggestion.Manual(
                documentId,
                category,
                segments,
                page.CharStart,
                ManualKind.Area,
                [new SuggestionRegion { PageNumber = page.PageNumber, X0 = box.X0, Y0 = box.Y0, X1 = box.X1, Y1 = box.Y1 }],
                userId,
                now));
        }
        else
        {
            foreach (var range in command.Ranges!)
            {
                if (range.Start < 0 || range.End > text.Text.Length || range.Start >= range.End)
                {
                    return Result.Invalid<SuggestionDecisionDto>("ranges", "A selection is outside the document's text. Reload the page and select it again.");
                }

                var pieces = ManualSelection.FromRange(text, range.Start, range.End);
                if (pieces.Count == 0)
                {
                    return Result.Invalid<SuggestionDecisionDto>("ranges", "A selection holds only spaces or line breaks. Select the words to redact.");
                }

                var regions = RegionBuilder.Build(layout, pieces);
                candidates.Add(Suggestion.Manual(
                    documentId,
                    category,
                    pieces.Select(r => new TextSpan(r.Start, r.End)).ToList(),
                    pieces[0].Start,
                    ManualKind.Text,
                    regions.Select(r => new SuggestionRegion { PageNumber = r.PageNumber, X0 = r.Box.X0, Y0 = r.Box.Y0, X1 = r.Box.X1, Y1 = r.Box.Y1 }),
                    userId,
                    now));
            }
        }

        // The same text in the same category is not marked twice (a repeated range in one call included).
        var existing = (await db.Suggestions.AsNoTracking()
                .Where(s => s.DocumentId == documentId && s.CategoryCode == category)
                .Select(s => s.Segments)
                .ToListAsync(cancellationToken))
            .Where(s => s.Count > 0)
            .Select(SegmentKey)
            .ToHashSet(StringComparer.Ordinal);
        var added = candidates.Where(c => c.Segments.Count == 0 || existing.Add(SegmentKey(c.Segments))).ToList();
        var skipped = candidates.Count - added.Count;
        if (added.Count == 0)
        {
            return Result.Conflict<SuggestionDecisionDto>(
                "Already marked",
                "That text is already a suggestion in this category. Select it in the list to change its decision.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Suggestions.AddRange(added);
        await db.SaveChangesAsync(cancellationToken);
        var documentStatus = await StartReviewAsync(document, cancellationToken);

        // How it was marked, where and how much: never the text.
        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.SuggestionAddedManually,
                AuditEntityTypes.Document,
                documentId.ToString(CultureInfo.InvariantCulture),
                document.RequestId,
                documentId,
                new
                {
                    category,
                    kind = command.Area is null ? nameof(ManualKind.Text) : nameof(ManualKind.Area),
                    suggestionIds = added.Select(s => s.Id).ToList(),
                    skippedAlreadyMarked = skipped,
                    pages = added.SelectMany(s => s.Regions).Select(r => r.PageNumber).Distinct().Order().ToList(),
                    characterCount = added.Sum(s => s.Segments.Sum(g => g.End - g.Start)),
                    documentStatus = documentStatus != document.Status ? documentStatus.ToString() : null,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Result.Ok(await DecisionAsync(documentId, added.Select(s => s.Id).ToHashSet(), skipped, cancellationToken));
    }

    public async Task<Result<SuggestionDecisionDto>> RemoveManualAsync(long id, string? rowVersion, CancellationToken cancellationToken = default)
    {
        var (suggestion, document, refusal) = await LoadForDecisionAsync(id, rowVersion, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!suggestion!.CanRemove)
        {
            return Result.Conflict<SuggestionDecisionDto>(
                "Only manual redactions can be removed",
                "Reject a suggestion from the rules instead; it then stays in the list with its decision.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Suggestions.Remove(suggestion);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Conflict<SuggestionDecisionDto>();
        }

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.SuggestionRemovedManually,
                AuditEntityTypes.Suggestion,
                id.ToString(CultureInfo.InvariantCulture),
                document!.RequestId,
                suggestion.DocumentId,
                new { category = suggestion.CategoryCode, status = suggestion.Status.ToString(), detector = suggestion.DetectorId }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return Result.Ok(await DecisionAsync(suggestion.DocumentId, [], skipped: 0, cancellationToken));
    }

    /// <summary>Points: about a third of a line of 10 pt text. Smaller boxes are almost always a stray click.</summary>
    private const double MinAreaPoints = 4;

    private static Result<SuggestionDecisionDto>? ValidateManual(AddManualRedactionCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Category) || !Categories.IsKnown(command.Category))
        {
            return Result.Invalid<SuggestionDecisionDto>("category", "Choose a category.");
        }

        var hasRanges = command.Ranges is { Count: > 0 };
        if (hasRanges == (command.Area is not null))
        {
            return Result.Invalid<SuggestionDecisionDto>("ranges", "Select some text or draw a box, not both.");
        }

        if (hasRanges && command.Ranges!.Count > AddManualRedactionCommand.MaxRanges)
        {
            return Result.Invalid<SuggestionDecisionDto>("ranges", $"Mark at most {AddManualRedactionCommand.MaxRanges} matches at a time.");
        }

        if (command.Area is { } a && !(double.IsFinite(a.X0) && double.IsFinite(a.Y0) && double.IsFinite(a.X1) && double.IsFinite(a.Y1)))
        {
            return Result.Invalid<SuggestionDecisionDto>("area", "The box's corners must be numbers.");
        }

        return null;
    }

    private static string SegmentKey(IReadOnlyList<TextSpan> segments) =>
        string.Join(',', segments.Select(s => $"{s.Start}-{s.End}"));

    /// <summary>The tracked suggestion and its document, or the result that refuses the decision.</summary>
    private async Task<(Suggestion? Suggestion, DocumentRef? Document, Result<SuggestionDecisionDto>? Refusal)> LoadForDecisionAsync(
        long id,
        string? rowVersionText,
        CancellationToken cancellationToken)
    {
        if (!RowVersions.TryDecode(rowVersionText, out var rowVersion))
        {
            return (null, null, Result.Invalid<SuggestionDecisionDto>(
                nameof(DecideSuggestionCommand.RowVersion),
                "The concurrency token is missing or malformed. Reload the suggestions and try again."));
        }

        var suggestion = await db.Suggestions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (suggestion is null)
        {
            return (null, null, Result.NotFound<SuggestionDecisionDto>());
        }

        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == suggestion.DocumentId)
            .Select(d => new DocumentRef(d.Id, d.RequestId, d.Status))
            .SingleAsync(cancellationToken);
        if (!Document.IsOpenForReview(document.Status))
        {
            return (null, null, Result.Conflict<SuggestionDecisionDto>(
                "This document is not open for review",
                "Decisions can be changed until the document is submitted for approval."));
        }

        if (!suggestion.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return (null, null, Result.Conflict<SuggestionDecisionDto>());
        }

        // The database re-checks the token on save, which catches a change between this read and the write.
        db.Entry(suggestion).Property(s => s.RowVersion).OriginalValue = rowVersion;
        return (suggestion, document, null);
    }

    /// <summary>
    /// Moves a document to InReview on its first decision. A conditional update rather than a tracked change,
    /// so two reviewers' first decisions on different suggestions do not conflict over the document row.
    /// </summary>
    private async Task<DocumentStatus> StartReviewAsync(DocumentRef document, CancellationToken cancellationToken)
    {
        var next = Document.StatusAfterDecision(document.Status);
        if (next != document.Status)
        {
            await db.Documents
                .Where(d => d.Id == document.Id && d.Status == document.Status)
                .ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, next), cancellationToken);
        }

        return next;
    }

    private async Task<SuggestionDecisionDto> DecisionAsync(int documentId, IReadOnlyCollection<long> ids, int skipped, CancellationToken cancellationToken)
    {
        var status = await db.Documents.AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(d => d.Status)
            .SingleAsync(cancellationToken);
        var (suggestions, progress) = await ReadDocumentAsync(documentId, cancellationToken);
        return new SuggestionDecisionDto(suggestions.Where(s => ids.Contains(s.Id)).ToList(), skipped, status, progress);
    }

    /// <summary>Every suggestion of the document as DTOs, in text order, with occurrence groups and progress.</summary>
    private async Task<(IReadOnlyList<SuggestionDto> Suggestions, ReviewProgressDto Progress)> ReadDocumentAsync(int documentId, CancellationToken cancellationToken)
    {
        var names = await db.SuggestionCategories.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.DisplayName, cancellationToken);

        var suggestions = await db.Suggestions.AsNoTracking()
            .Include(s => s.Regions)
            .Where(s => s.DocumentId == documentId)
            .OrderBy(s => s.CharStart)
            .ThenBy(s => s.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        var deciderIds = suggestions.Select(s => s.DecidedByUserId).OfType<string>().Distinct().ToList();
        var userNames = await db.Users.AsNoTracking()
            .Where(u => deciderIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName, cancellationToken);

        // Groups are computed here, from the text, so the client never compares sensitive values itself.
        var text = suggestions.Count > 0 ? await ReadTextAsync(documentId, cancellationToken) : string.Empty;
        var groups = suggestions
            .GroupBy(s => KeyOf(s, text))
            .SelectMany(g => g.Select(s => (s.Id, GroupId: g.Min(x => x.Id), Count: g.Count())))
            .ToDictionary(x => x.Id, x => (x.GroupId, x.Count));

        var dtos = suggestions.Select(s => new SuggestionDto(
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
            s.DecidedByUserId is { } decider ? userNames.GetValueOrDefault(decider) : null,
            s.DecidedAtUtc is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
            groups[s.Id].GroupId,
            groups[s.Id].Count,
            RowVersions.Encode(s.RowVersion),
            s.Regions
                .OrderBy(r => r.Id)
                .Select(r => new SuggestionRegionDto(r.PageNumber, r.X0, r.Y0, r.X1, r.Y1))
                .ToList())).ToList();

        var progress = new ReviewProgressDto(
            suggestions.Count,
            suggestions.Count(s => s.Status == SuggestionStatus.Pending),
            suggestions.Count(s => s.Status == SuggestionStatus.Accepted),
            suggestions.Count(s => s.Status == SuggestionStatus.Rejected));

        return (dtos, progress);
    }

    private async Task<string> ReadTextAsync(int documentId, CancellationToken cancellationToken) =>
        await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == documentId)
            .Select(t => t.Text)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

    /// <summary>A box drawn over a picture holds no text, so it is its own group: it repeats nothing.</summary>
    private static string KeyOf(Suggestion suggestion, string text) =>
        suggestion.Segments.Count == 0
            ? $"area|{suggestion.Id.ToString(CultureInfo.InvariantCulture)}"
            : Occurrences.Key(suggestion.CategoryCode, Occurrences.ValueOf(text, suggestion.Segments.Select(s => (s.Start, s.End))));

    private string RequireUser() =>
        currentUser.UserId ?? throw new InvalidOperationException("A decision requires a signed-in user.");

    private sealed record DocumentRef(int Id, int RequestId, DocumentStatus Status);
}
