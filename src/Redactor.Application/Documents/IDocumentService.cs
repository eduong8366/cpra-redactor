using Redactor.Application.Common;
using Redactor.Domain.Documents;

namespace Redactor.Application.Documents;

public interface IDocumentService
{
    /// <summary>
    /// Validates the file (type, size, pages, encryption, text layer), stores it and queues text extraction.
    /// Invalid files are not stored. NotFound when the request does not exist.
    /// </summary>
    Task<Result<DocumentDto>> UploadAsync(int requestId, string? fileName, Stream content, CancellationToken cancellationToken = default);

    /// <summary>NotFound when the request does not exist.</summary>
    Task<Result<IReadOnlyList<DocumentDto>>> ListForRequestAsync(int requestId, CancellationToken cancellationToken = default);

    Task<Result<DocumentDto>> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>The original file. NotFound when the document or its file is missing.</summary>
    Task<Result<DocumentFile>> OpenFileAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Canonical text with page and word geometry. Conflict while text has not been extracted yet.</summary>
    Task<Result<DocumentTextDto>> GetTextAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Queues a failed document again. Invalid unless processing failed.</summary>
    Task<Result<DocumentDto>> ReprocessAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Deletes the document, its derived data and the stored file.</summary>
    Task<Result<DocumentDto>> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

public sealed record DocumentDto(
    int Id,
    int RequestId,
    string FileName,
    long SizeBytes,
    int PageCount,
    DocumentStatus Status,
    string? FailureReason,
    bool AiIncomplete,
    string Sha256,
    string UploadedByUserId,
    string? UploadedByUserName,
    DateTime UploadedAtUtc,
    DateTime? ProcessedAtUtc,
    DateTime PurgeAfterUtc);

/// <summary>An open stream over the original file. The caller disposes it.</summary>
public sealed record DocumentFile(Stream Content, string FileName, string Sha256);

/// <param name="Text">The canonical text: words separated by ' ', lines by '\n', pages by '\f'.</param>
public sealed record DocumentTextDto(
    int DocumentId,
    string Text,
    IReadOnlyList<DocumentPageDto> Pages,
    IReadOnlyList<DocumentWordDto> Words);

/// <summary>Coordinates are PDF points with the origin at the bottom left, before rotation.</summary>
public sealed record DocumentPageDto(int PageNumber, double Width, double Height, int Rotation, int CharStart, int CharEnd);

public sealed record DocumentWordDto(int PageNumber, int LineIndex, int CharStart, int CharEnd, double X0, double Y0, double X1, double Y1);
