using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Documents;
using Redactor.Detection.Text;
using Redactor.Domain.Documents;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// Claims and runs one queued job. Scoped: the worker creates a scope per job so each gets a fresh DbContext.
/// Logs carry ids and exception types only, never exception messages, which could quote document text.
/// </summary>
public sealed partial class DocumentJobProcessor(
    RedactorDbContext db,
    IDocumentStore store,
    IPdfExtractor extractor,
    IAuditLog auditLog,
    IAgencyClock clock,
    IOptions<ProcessingOptions> options,
    ILogger<DocumentJobProcessor> logger)
{
    public const string UnreadableReason =
        "The PDF could not be read. It may be damaged. Save it again as a PDF and upload the new copy.";

    public const string FailedReason =
        "Text extraction failed after several attempts. Try processing it again; if it fails again, upload a new copy of the PDF.";

    private const string MissingFileReason = "The stored file is missing. Delete this document and upload it again.";

    /// <summary>Runs the next due job, if any. Returns false when the queue had nothing due.</summary>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        var jobId = await ClaimAsync(cancellationToken);
        if (jobId is null)
        {
            return false;
        }

        var job = await db.ProcessingJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            // The document (and with it the job) was deleted after the claim.
            return true;
        }

        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == job.DocumentId, cancellationToken);
        if (document is null || document.Status is not (DocumentStatus.Uploaded or DocumentStatus.Processing))
        {
            job.FailPermanently(document is null ? "DocumentMissing" : "DocumentNotQueued", clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }

        document.StartProcessing();
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var bytes = await ReadAsync(document.StorageKey, cancellationToken);
            var text = extractor.Extract(bytes);
            await SaveExtractionAsync(job.Id, document.Id, text, cancellationToken);
            LogExtracted(logger, document.Id, text.Pages.Count, text.Words.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down: the lease runs out and the job is claimed again later.
            throw;
        }
        catch (Exception ex) when (ex is PdfUnreadableException or FileNotFoundException)
        {
            var reason = ex is FileNotFoundException ? MissingFileReason : UnreadableReason;
            await RecordFailureAsync(job.Id, document.Id, ex, permanent: true, reason, cancellationToken);
        }
#pragma warning disable CA1031 // Any other failure is retried, then reported on the document; the worker keeps running.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            await RecordFailureAsync(job.Id, document.Id, ex, permanent: false, FailedReason, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Atomically takes the oldest due job: pending and due, or running with an expired lease (its worker died).
    /// READPAST lets several workers claim different jobs without blocking each other.
    /// </summary>
    private async Task<long?> ClaimAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var leaseUntil = now + options.Value.Lease;
        var pending = nameof(ProcessingJobStatus.Pending);
        var running = nameof(ProcessingJobStatus.Running);

        // Materialized without composition: EF must not wrap an UPDATE in a subquery.
        var claimed = await db.Database.SqlQuery<long>(
            $"""
            WITH next AS (
                SELECT TOP (1) *
                FROM dbo.ProcessingJobs WITH (ROWLOCK, READPAST, UPDLOCK)
                WHERE (Status = {pending} AND NextAttemptAtUtc <= {now})
                   OR (Status = {running} AND LockedUntilUtc < {now})
                ORDER BY NextAttemptAtUtc, Id
            )
            UPDATE next
            SET Status = {running}, Attempts = Attempts + 1, LockedUntilUtc = {leaseUntil}
            OUTPUT inserted.Id AS Value;
            """).ToListAsync(cancellationToken);

        return claimed.Count == 0 ? null : claimed[0];
    }

    private async Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using var stream = await store.OpenReadAsync(key, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private async Task SaveExtractionAsync(long jobId, int documentId, CanonicalText text, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A reprocessed document replaces whatever an earlier attempt stored.
        await db.DocumentWords.Where(w => w.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
        await db.DocumentPages.Where(p => p.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);
        await db.DocumentTexts.Where(t => t.DocumentId == documentId).ExecuteDeleteAsync(cancellationToken);

        db.DocumentTexts.Add(new DocumentText(documentId, text.Text));

        var lettersByPage = text.Letters.GroupBy(l => l.PageNumber).ToDictionary(g => g.Key, g => (IReadOnlyList<TextLetter>)g.ToList());
        db.DocumentPages.AddRange(text.Pages.Select(p => new DocumentPage
        {
            DocumentId = documentId,
            PageNumber = p.PageNumber,
            Width = p.Width,
            Height = p.Height,
            Rotation = p.Rotation,
            CharStart = p.CharStart,
            CharEnd = p.CharEnd,
            LetterBoxes = LetterBoxCodec.Encode(lettersByPage.GetValueOrDefault(p.PageNumber, [])),
        }));

        db.DocumentWords.AddRange(text.Words.Select(w => new DocumentWord
        {
            DocumentId = documentId,
            PageNumber = w.PageNumber,
            LineIndex = w.LineIndex,
            CharStart = w.CharStart,
            CharEnd = w.CharEnd,
            X0 = w.Box.X0,
            Y0 = w.Box.Y0,
            X1 = w.Box.X1,
            Y1 = w.Box.Y1,
        }));

        var document = await db.Documents.FirstAsync(d => d.Id == documentId, cancellationToken);
        var job = await db.ProcessingJobs.FirstAsync(j => j.Id == jobId, cancellationToken);
        document.CompleteExtraction(text.Pages.Count, clock.UtcNow);
        job.Succeed(clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.DocumentExtracted,
                AuditEntityTypes.Document,
                ToId(documentId),
                document.RequestId,
                documentId,
                new { pageCount = text.Pages.Count, wordCount = text.Words.Count, characterCount = text.Text.Length })
            {
                ActorRole = AuditActors.System,
            },
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task RecordFailureAsync(long jobId, int documentId, Exception ex, bool permanent, string reason, CancellationToken cancellationToken)
    {
        // Drop whatever the failed attempt left in the change tracker, then reload.
        db.ChangeTracker.Clear();
        var errorType = ex.GetType().Name;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var job = await db.ProcessingJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (job is null || document is null)
        {
            return;
        }

        var now = clock.UtcNow;
        var willRetry = false;
        if (permanent)
        {
            job.FailPermanently(errorType, now);
        }
        else
        {
            willRetry = job.FailAttempt(errorType, options.Value.MaxAttempts, now);
        }

        if (willRetry)
        {
            LogRetrying(logger, documentId, job.Attempts, errorType);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        LogFailed(logger, documentId, job.Attempts, errorType);
        document.Fail(reason, now);
        await db.SaveChangesAsync(cancellationToken);

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.DocumentProcessingFailed,
                AuditEntityTypes.Document,
                ToId(documentId),
                document.RequestId,
                documentId,
                new { error = errorType, attempts = job.Attempts })
            {
                ActorRole = AuditActors.System,
            },
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static string ToId(int id) => id.ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracted document {DocumentId}: {PageCount} pages, {WordCount} words.")]
    private static partial void LogExtracted(ILogger logger, int documentId, int pageCount, int wordCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Processing document {DocumentId} failed on attempt {Attempt} ({ExceptionType}); it will be retried.")]
    private static partial void LogRetrying(ILogger logger, int documentId, int attempt, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Processing document {DocumentId} failed after {Attempts} attempts ({ExceptionType}).")]
    private static partial void LogFailed(ILogger logger, int documentId, int attempts, string exceptionType);
}
