using Redactor.Application.Common;

namespace Redactor.Application.Exports;

public interface IExportService
{
    /// <summary>
    /// Redacts every accepted suggestion's regions, sanitizes and verifies the result (Supervisor). The file is
    /// stored, and the document marked Exported, only when every check passes; a failed export keeps its report.
    /// Conflict when the document is not approved, a suggestion is pending, or the engine refuses the file.
    /// Audited.
    /// </summary>
    Task<Result<ExportDto>> CreateAsync(int documentId, CancellationToken cancellationToken = default);

    /// <summary>The export with its verification report.</summary>
    Task<Result<ExportDto>> GetAsync(long exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The redacted file. Conflict unless the export passed verification, is the document's latest and the
    /// document is still Exported (a return withdraws it). Audited, because a download is a release.
    /// </summary>
    Task<Result<ExportFile>> OpenFileAsync(long exportId, CancellationToken cancellationToken = default);
}

public sealed record ExportDto(
    long Id,
    int DocumentId,
    int RequestId,
    bool VerificationPassed,
    bool CanDownload,
    int RedactionCount,
    long? SizeBytes,
    string? Sha256,
    string Engine,
    string? CreatedByUserName,
    DateTime CreatedAtUtc,
    VerificationReport Report);

public sealed record ExportFile(Stream Content, string FileName, string Sha256);
