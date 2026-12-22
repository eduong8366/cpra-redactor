using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Documents;
using Redactor.Domain;
using Redactor.Domain.Documents;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Documents;

public sealed partial class DocumentService(
    RedactorDbContext db,
    IDocumentStore store,
    IPdfExtractor extractor,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock,
    JobSignal signal,
    IOptions<DocumentOptions> options,
    ILogger<DocumentService> logger) : IDocumentService
{
    private const int PurgeBatchSize = 50;

    public async Task<Result<DocumentDto>> UploadAsync(int requestId, string? fileName, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Uploading requires a signed-in user.");
        var limits = options.Value;

        if (!await db.RecordsRequests.AnyAsync(r => r.Id == requestId, cancellationToken))
        {
            return Result.NotFound<DocumentDto>();
        }

        var (bytes, totalLength) = await ReadBoundedAsync(content, limits.MaxFileBytes, cancellationToken);
        if (UploadValidator.CheckBytes(bytes, totalLength, limits) is { } byteProblem)
        {
            return Result.Invalid<DocumentDto>(UploadValidator.FileField, byteProblem);
        }

        var inspection = extractor.Inspect(bytes);
        if (UploadValidator.CheckInspection(inspection, limits) is { } pdfProblem)
        {
            return Result.Invalid<DocumentDto>(UploadValidator.FileField, pdfProblem);
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var key = $"documents/{Guid.NewGuid():N}.pdf";
        await using (var stream = new MemoryStream(bytes, writable: false))
        {
            await store.SaveAsync(key, stream, cancellationToken);
        }

        Document document;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            document = Document.Create(
                requestId,
                fileName ?? string.Empty,
                key,
                sha256,
                bytes.Length,
                inspection.PageCount,
                userId,
                clock.UtcNow,
                TimeSpan.FromDays(limits.RetentionDays));
            db.Documents.Add(document);
            await db.SaveChangesAsync(cancellationToken);

            db.ProcessingJobs.Add(ProcessingJob.Create(document.Id, ProcessingJobType.ExtractText, clock.UtcNow));
            await db.SaveChangesAsync(cancellationToken);

            // The file name is left out: it can contain personal information.
            await auditLog.AppendAsync(
                new AuditRecord(
                    AuditActions.DocumentUploaded,
                    AuditEntityTypes.Document,
                    ToId(document.Id),
                    RequestId: requestId,
                    DocumentId: document.Id,
                    Details: new { sha256, sizeBytes = bytes.Length, pageCount = inspection.PageCount }),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await store.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        signal.Notify();
        return await GetAsync(document.Id, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<DocumentDto>>> ListForRequestAsync(int requestId, CancellationToken cancellationToken = default)
    {
        if (!await db.RecordsRequests.AnyAsync(r => r.Id == requestId, cancellationToken))
        {
            return Result.NotFound<IReadOnlyList<DocumentDto>>();
        }

        var items = await Project(db.Documents.AsNoTracking().Where(d => d.RequestId == requestId)
                .OrderByDescending(d => d.UploadedAtUtc)
                .ThenByDescending(d => d.Id))
            .ToListAsync(cancellationToken);

        return Result.Ok<IReadOnlyList<DocumentDto>>(items.Select(ToDto).ToList());
    }

    public async Task<Result<DocumentDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await Project(db.Documents.AsNoTracking().Where(d => d.Id == id)).FirstOrDefaultAsync(cancellationToken);
        return row is null ? Result.NotFound<DocumentDto>() : Result.Ok(ToDto(row));
    }

    public async Task<Result<DocumentFile>> OpenFileAsync(int id, CancellationToken cancellationToken = default)
    {
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new { d.StorageKey, d.OriginalFileName, d.Sha256 })
            .FirstOrDefaultAsync(cancellationToken);
        if (document is null)
        {
            return Result.NotFound<DocumentFile>();
        }

        try
        {
            var stream = await store.OpenReadAsync(document.StorageKey, cancellationToken);
            return Result.Ok(new DocumentFile(stream, document.OriginalFileName, document.Sha256));
        }
        catch (FileNotFoundException)
        {
            LogStoredFileMissing(logger, id);
            return Result.NotFound<DocumentFile>();
        }
    }

    public async Task<Result<DocumentTextDto>> GetTextAsync(int id, CancellationToken cancellationToken = default)
    {
        var status = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => (DocumentStatus?)d.Status)
            .FirstOrDefaultAsync(cancellationToken);
        if (status is null)
        {
            return Result.NotFound<DocumentTextDto>();
        }

        var text = await db.DocumentTexts.AsNoTracking()
            .Where(t => t.DocumentId == id)
            .Select(t => t.Text)
            .FirstOrDefaultAsync(cancellationToken);
        if (text is null)
        {
            return status == DocumentStatus.Failed
                ? Result.Conflict<DocumentTextDto>("Text is not available", "Processing failed, so there is no extracted text.")
                : Result.Conflict<DocumentTextDto>("Text is not ready yet", "The text is still being extracted. Try again in a moment.");
        }

        var pages = await db.DocumentPages.AsNoTracking()
            .Where(p => p.DocumentId == id)
            .OrderBy(p => p.PageNumber)
            .Select(p => new DocumentPageDto(p.PageNumber, p.Width, p.Height, p.Rotation, p.CharStart, p.CharEnd))
            .ToListAsync(cancellationToken);

        var words = await db.DocumentWords.AsNoTracking()
            .Where(w => w.DocumentId == id)
            .OrderBy(w => w.CharStart)
            .Select(w => new DocumentWordDto(w.PageNumber, w.LineIndex, w.CharStart, w.CharEnd, w.X0, w.Y0, w.X1, w.Y1))
            .ToListAsync(cancellationToken);

        return Result.Ok(new DocumentTextDto(id, text, pages, words));
    }

    public async Task<Result<DocumentDto>> ReprocessAsync(int id, CancellationToken cancellationToken = default)
    {
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null)
        {
            return Result.NotFound<DocumentDto>();
        }

        try
        {
            document.Requeue();
        }
        catch (DomainValidationException ex)
        {
            return Result.Invalid<DocumentDto>(ex.Errors);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            db.ProcessingJobs.Add(ProcessingJob.Create(document.Id, ProcessingJobType.ExtractText, clock.UtcNow));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Conflict<DocumentDto>();
        }

        await auditLog.AppendAsync(
            new AuditRecord(AuditActions.DocumentReprocessed, AuditEntityTypes.Document, ToId(id), document.RequestId, id),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        signal.Notify();
        return await GetAsync(id, cancellationToken);
    }

    public async Task<Result<DocumentDto>> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var existing = await GetAsync(id, cancellationToken);
        if (existing.Status != ResultStatus.Ok)
        {
            return existing;
        }

        var document = existing.Value!;
        var deleted = await DeleteCoreAsync(
            id,
            new AuditRecord(
                AuditActions.DocumentDeleted,
                AuditEntityTypes.Document,
                ToId(id),
                document.RequestId,
                id,
                new { document.Sha256, document.Status }),
            cancellationToken);

        return deleted ? existing : Result.NotFound<DocumentDto>();
    }

    /// <summary>Deletes documents past their retention date. Returns how many were deleted.</summary>
    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var expired = await db.Documents.AsNoTracking()
            .Where(d => d.PurgeAfterUtc <= now)
            .OrderBy(d => d.PurgeAfterUtc)
            .Select(d => new { d.Id, d.RequestId })
            .Take(PurgeBatchSize)
            .ToListAsync(cancellationToken);

        var count = 0;
        foreach (var document in expired)
        {
            var record = new AuditRecord(
                AuditActions.DocumentPurged,
                AuditEntityTypes.Document,
                ToId(document.Id),
                document.RequestId,
                document.Id,
                new { reason = "retention" })
            {
                ActorRole = AuditActors.System,
            };

            if (await DeleteCoreAsync(document.Id, record, cancellationToken))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Deletes the rows (pages, words, text, jobs, suggestions, approvals and exports cascade) with the audit
    /// event in one transaction, then the stored original and export files. A file left behind by a failed
    /// delete is caught by the Blob lifecycle rule in production.
    /// </summary>
    private async Task<bool> DeleteCoreAsync(int id, AuditRecord record, CancellationToken cancellationToken)
    {
        string? key;
        List<string> exportKeys;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            key = await db.Documents.Where(d => d.Id == id).Select(d => d.StorageKey).FirstOrDefaultAsync(cancellationToken);
            exportKeys = await db.DocumentExports.Where(e => e.DocumentId == id && e.StorageKey != null).Select(e => e.StorageKey!).ToListAsync(cancellationToken);
            if (key is null || await db.Documents.Where(d => d.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
            {
                return false;
            }

            await auditLog.AppendAsync(record, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var storageKey in exportKeys.Prepend(key))
        {
            try
            {
                await store.DeleteAsync(storageKey, CancellationToken.None);
            }
#pragma warning disable CA1031 // The rows are gone; a leftover file is logged, not surfaced to the user.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogStoredFileNotDeleted(logger, id, ex.GetType().Name);
            }
        }

        return true;
    }

    /// <summary>Reads at most <paramref name="max"/> + 1 bytes, so an oversized upload is detected without buffering all of it.</summary>
    private static async Task<(byte[] Bytes, long TotalLength)> ReadBoundedAsync(Stream content, long max, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > max)
            {
                return ([], buffer.Length);
            }
        }

        return (buffer.ToArray(), buffer.Length);
    }

    private static string ToId(int id) => id.ToString(CultureInfo.InvariantCulture);

    private IQueryable<DocumentRow> Project(IQueryable<Document> documents) =>
        documents.Select(d => new DocumentRow(d, db.Users.Where(u => u.Id == d.UploadedByUserId).Select(u => u.UserName).FirstOrDefault()));

    private static DocumentDto ToDto(DocumentRow row)
    {
        var d = row.Document;
        return new DocumentDto(
            d.Id,
            d.RequestId,
            d.OriginalFileName,
            d.SizeBytes,
            d.PageCount,
            d.Status,
            d.FailureReason,
            d.AiIncomplete,
            d.Sha256,
            d.UploadedByUserId,
            row.UploadedByUserName,
            DateTime.SpecifyKind(d.UploadedAtUtc, DateTimeKind.Utc),
            d.ProcessedAtUtc is { } processed ? DateTime.SpecifyKind(processed, DateTimeKind.Utc) : null,
            DateTime.SpecifyKind(d.PurgeAfterUtc, DateTimeKind.Utc));
    }

    private sealed record DocumentRow(Document Document, string? UploadedByUserName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored file for document {DocumentId} is missing.")]
    private static partial void LogStoredFileMissing(ILogger logger, int documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored file for deleted document {DocumentId} was not deleted ({ExceptionType}).")]
    private static partial void LogStoredFileNotDeleted(ILogger logger, int documentId, string exceptionType);
}
