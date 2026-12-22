using Redactor.Application.Common;
using Redactor.Domain.Documents;

namespace Redactor.Application.Workflow;

/// <summary>Submit, approve and return (section <c>Workflow</c> holds the options).</summary>
public interface IWorkflowService
{
    /// <summary>The document's approval history and exports, newest first, with what the user may do next.</summary>
    Task<Result<WorkflowDto>> GetAsync(int documentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hands a fully decided review to a supervisor. Conflict while a suggestion is pending or the document is
    /// not in review. Audited.
    /// </summary>
    Task<Result<WorkflowDto>> SubmitAsync(int documentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a submitted review (Supervisor). Conflict when the document is not submitted, a suggestion is
    /// pending, or the approver submitted it and duties are separated. Audited.
    /// </summary>
    Task<Result<WorkflowDto>> ApproveAsync(int documentId, WorkflowDecisionCommand command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the document back to review with a comment (Supervisor). Withdraws an approval, and with it the
    /// download of any export. Audited without the comment.
    /// </summary>
    Task<Result<WorkflowDto>> ReturnAsync(int documentId, WorkflowDecisionCommand command, CancellationToken cancellationToken = default);
}

public sealed record WorkflowDecisionCommand(string? Comment);

public sealed class WorkflowOptions
{
    public const string SectionName = "Workflow";

    /// <summary>The person who submitted a review cannot approve it. On by default; a one-person demo can turn it off.</summary>
    public bool RequireSeparateApprover { get; set; } = true;
}

/// <param name="Status">The document's status.</param>
/// <param name="SubmittedByUserName">Who last submitted the review.</param>
/// <param name="CanSubmit">The current user may submit now (review open, nothing pending).</param>
/// <param name="CanDecide">The current user may approve or return now.</param>
/// <param name="CannotApproveReason">Why the current user may return but not approve (separation of duties).</param>
/// <param name="CanExport">The current user may create an export now.</param>
/// <param name="Pending">Suggestions still pending.</param>
public sealed record WorkflowDto(
    int DocumentId,
    DocumentStatus Status,
    string? SubmittedByUserName,
    DateTime? SubmittedAtUtc,
    int Pending,
    bool CanSubmit,
    bool CanDecide,
    string? CannotApproveReason,
    bool CanReturn,
    bool CanExport,
    IReadOnlyList<ApprovalDto> Approvals,
    IReadOnlyList<ExportSummaryDto> Exports);

public sealed record ApprovalDto(long Id, ApprovalDecision Decision, string? Comment, string? DecidedByUserName, DateTime DecidedAtUtc);

/// <param name="CanDownload">The export passed verification, is the latest, and the document is still exported.</param>
public sealed record ExportSummaryDto(
    long Id,
    bool VerificationPassed,
    bool CanDownload,
    int RedactionCount,
    long? SizeBytes,
    string? Sha256,
    string? CreatedByUserName,
    DateTime CreatedAtUtc);
