using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Documents;
using Redactor.Application.Exports;
using Redactor.Domain.Documents;
using Redactor.Domain.Suggestions;
using Redactor.Infrastructure.Persistence;
using Redactor.Infrastructure.Workflow;

namespace Redactor.Infrastructure.Exports;

public sealed partial class ExportService(
    RedactorDbContext db,
    IDocumentStore store,
    IPdfRedactor redactor,
    IExportVerifier verifier,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock,
    ILogger<ExportService> logger) : IExportService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<ExportDto>> CreateAsync(int documentId, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Exporting requires a signed-in user.");
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null)
        {
            return Result.NotFound<ExportDto>();
        }

        if (!Document.CanExport(document.Status))
        {
            return Result.Conflict<ExportDto>("This document is not approved", "A supervisor must approve the review before it can be exported.");
        }

        var suggestions = await db.Suggestions.AsNoTracking()
            .Include(s => s.Regions)
            .Where(s => s.DocumentId == documentId && s.Status != SuggestionStatus.Rejected)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        if (suggestions.Any(s => s.Status == SuggestionStatus.Pending))
        {
            return Result.Conflict<ExportDto>("A suggestion is pending", "Return the document so the reviewer can decide every suggestion.");
        }

        var approval = await db.Approvals.AsNoTracking()
            .Where(a => a.DocumentId == documentId && a.Decision == ApprovalDecision.Approved)
            .OrderByDescending(a => a.DecidedAtUtc)
            .ThenByDescending(a => a.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (approval is null)
        {
            return Result.Conflict<ExportDto>("This document is not approved", "No approval was found for this document.");
        }

        var text = await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == documentId)
            .Select(t => t.Text)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var accepted = suggestions.OrderBy(s => s.CharStart).ThenBy(s => s.Id).ToList();
        var boxes = accepted
            .SelectMany(s => s.Regions)
            .Select(r => new RedactionBox(r.PageNumber, r.X0, r.Y0, r.X1, r.Y1))
            .ToList();
        var input = new VerificationInput(
            boxes,
            accepted.SelectMany(s => s.Segments.Select(g => new RedactedValue(s.Id, Slice(text, g)))).ToList(),
            text,
            accepted.SelectMany(s => s.Segments).Select(g => (g.Start, g.End)).ToList());

        byte[] original;
        try
        {
            await using var stream = await store.OpenReadAsync(document.StorageKey, cancellationToken);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            original = buffer.ToArray();
        }
        catch (FileNotFoundException)
        {
            return Result.Conflict<ExportDto>("The original file is missing", "The uploaded file is no longer stored, so it cannot be exported.");
        }

        // CPU-bound work, kept off the request thread.
        var (redacted, report) = await Task.Run(() => RedactAndVerify(original, boxes, input), cancellationToken);

        string? key = null;
        DocumentExport export;
        var now = clock.UtcNow;
        var reportJson = JsonSerializer.Serialize(report, Json);
        if (report.Passed && redacted is not null)
        {
            key = $"exports/{Guid.NewGuid():N}.pdf";
            await using (var content = new MemoryStream(redacted, writable: false))
            {
                await store.SaveAsync(key, content, cancellationToken);
            }

            export = DocumentExport.Passed(documentId, approval.Id, key, Convert.ToHexStringLower(SHA256.HashData(redacted)), redacted.Length, boxes.Count, redactor.Engine, reportJson, userId, now);
            document.MarkExported();
        }
        else
        {
            export = DocumentExport.Failed(documentId, approval.Id, boxes.Count, redactor.Engine, reportJson, userId, now);
        }

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.DocumentExports.Add(export);
            await db.SaveChangesAsync(cancellationToken);

            // Which checks failed and which suggestions they named: never a value.
            await auditLog.AppendAsync(
                new AuditRecord(
                    AuditActions.ExportCreated,
                    AuditEntityTypes.Export,
                    export.Id.ToString(CultureInfo.InvariantCulture),
                    document.RequestId,
                    documentId,
                    new
                    {
                        passed = report.Passed,
                        failedChecks = report.Checks.Where(c => !c.Passed).Select(c => c.Id).ToList(),
                        suggestionIds = report.Checks.Where(c => !c.Passed).SelectMany(c => c.SuggestionIds ?? []).Distinct().Order().ToList(),
                        approvalId = approval.Id,
                        redactionCount = boxes.Count,
                        sha256 = export.Sha256,
                        engine = redactor.Engine,
                    }),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await DeleteQuietlyAsync(key, documentId);
            return Result.Conflict<ExportDto>("The document changed while it was exported", "Someone returned or changed it. Reload and try again.");
        }
        catch
        {
            await DeleteQuietlyAsync(key, documentId);
            throw;
        }

        return await GetAsync(export.Id, cancellationToken);
    }

    public async Task<Result<ExportDto>> GetAsync(long exportId, CancellationToken cancellationToken = default)
    {
        var row = await db.DocumentExports.AsNoTracking()
            .Where(e => e.Id == exportId)
            .Join(db.Documents, e => e.DocumentId, d => d.Id, (e, d) => new { Export = e, d.Status, d.RequestId })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return Result.NotFound<ExportDto>();
        }

        var e = row.Export;
        var latestPassed = await LatestPassedIdAsync(e.DocumentId, cancellationToken);
        var userName = await db.Users.AsNoTracking().Where(u => u.Id == e.CreatedByUserId).Select(u => u.UserName).FirstOrDefaultAsync(cancellationToken);
        var report = JsonSerializer.Deserialize<VerificationReport>(e.VerificationReportJson, Json) ?? new VerificationReport(false, []);

        return Result.Ok(new ExportDto(
            e.Id,
            e.DocumentId,
            row.RequestId,
            e.VerificationPassed,
            WorkflowService.CanDownload(e, row.Status, latestPassed),
            e.RedactionCount,
            e.SizeBytes,
            e.Sha256,
            e.Engine,
            userName,
            DateTime.SpecifyKind(e.CreatedAtUtc, DateTimeKind.Utc),
            report));
    }

    public async Task<Result<ExportFile>> OpenFileAsync(long exportId, CancellationToken cancellationToken = default)
    {
        var row = await db.DocumentExports.AsNoTracking()
            .Where(e => e.Id == exportId)
            .Join(db.Documents, e => e.DocumentId, d => d.Id, (e, d) => new { Export = e, d.Status, d.RequestId, d.OriginalFileName })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return Result.NotFound<ExportFile>();
        }

        var e = row.Export;
        if (!e.VerificationPassed || e.StorageKey is null)
        {
            return Result.Conflict<ExportFile>("This export failed verification", "Its file was not kept. Read the verification report, then return the document or export it again.");
        }

        if (!WorkflowService.CanDownload(e, row.Status, await LatestPassedIdAsync(e.DocumentId, cancellationToken)))
        {
            return Result.Conflict<ExportFile>("This export is out of date", "The document was returned or exported again. Download its latest export instead.");
        }

        Stream stream;
        try
        {
            stream = await store.OpenReadAsync(e.StorageKey, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            LogExportFileMissing(logger, e.Id);
            return Result.NotFound<ExportFile>();
        }

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.ExportDownloaded,
                AuditEntityTypes.Export,
                e.Id.ToString(CultureInfo.InvariantCulture),
                row.RequestId,
                e.DocumentId,
                new { sha256 = e.Sha256, sizeBytes = e.SizeBytes }),
            cancellationToken);

        return Result.Ok(new ExportFile(stream, RedactedFileName(row.OriginalFileName), e.Sha256!));
    }

    /// <summary><c>memo.pdf</c> becomes <c>memo-redacted.pdf</c>.</summary>
    internal static string RedactedFileName(string original)
    {
        var name = Path.GetFileNameWithoutExtension(original);
        return Document.CleanFileName((string.IsNullOrWhiteSpace(name) ? "document" : name) + "-redacted.pdf");
    }

    private (byte[]? Redacted, VerificationReport Report) RedactAndVerify(byte[] original, IReadOnlyList<RedactionBox> boxes, VerificationInput input)
    {
        byte[] redacted;
        try
        {
            redacted = redactor.Redact(original, boxes);
        }
        catch (PdfRedactionException ex)
        {
            LogRedactionFailed(logger, ex.InnerException?.GetType().Name ?? nameof(PdfRedactionException));
            return (null, new VerificationReport(false, [new VerificationCheck("engine", "The redaction engine processed the file", false, ex.Message)]));
        }

        return (redacted, verifier.Verify(original, redacted, input));
    }

    private Task<long?> LatestPassedIdAsync(int documentId, CancellationToken cancellationToken) =>
        db.DocumentExports.AsNoTracking()
            .Where(x => x.DocumentId == documentId && x.VerificationPassed)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Select(x => (long?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private static string Slice(string text, TextSpan span) =>
        span.Start >= 0 && span.End <= text.Length && span.Start < span.End ? text[span.Start..span.End] : string.Empty;

    private async Task DeleteQuietlyAsync(string? key, int documentId)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await store.DeleteAsync(key, CancellationToken.None);
        }
#pragma warning disable CA1031 // The export was not recorded; a leftover file is logged and removed by the Blob lifecycle rule.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogExportFileNotDeleted(logger, documentId, ex.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The redaction engine refused a document ({ExceptionType}).")]
    private static partial void LogRedactionFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored file for export {ExportId} is missing.")]
    private static partial void LogExportFileMissing(ILogger logger, long exportId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An unrecorded export file for document {DocumentId} was not deleted ({ExceptionType}).")]
    private static partial void LogExportFileNotDeleted(ILogger logger, int documentId, string exceptionType);
}
