using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Workflow;
using Redactor.Domain;
using Redactor.Domain.Documents;
using Redactor.Domain.Security;
using Redactor.Domain.Suggestions;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Workflow;

public sealed class WorkflowService(
    RedactorDbContext db,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock,
    IOptions<WorkflowOptions> options) : IWorkflowService
{
    public async Task<Result<WorkflowDto>> GetAsync(int documentId, CancellationToken cancellationToken = default)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        return document is null ? Result.NotFound<WorkflowDto>() : Result.Ok(await ReadAsync(document, cancellationToken));
    }

    public Task<Result<WorkflowDto>> SubmitAsync(int documentId, CancellationToken cancellationToken = default) =>
        TransitionAsync(
            documentId,
            AuditActions.DocumentSubmitted,
            (document, pending, userId, now) =>
            {
                document.Submit(pending, userId, now);
                return null;
            },
            cancellationToken);

    public Task<Result<WorkflowDto>> ApproveAsync(int documentId, WorkflowDecisionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return TransitionAsync(
            documentId,
            AuditActions.DocumentApproved,
            (document, pending, userId, now) =>
            {
                var approval = Approval.Create(document.Id, ApprovalDecision.Approved, command.Comment, userId, now);
                document.Approve(pending, userId, options.Value.RequireSeparateApprover);
                return approval;
            },
            cancellationToken);
    }

    public Task<Result<WorkflowDto>> ReturnAsync(int documentId, WorkflowDecisionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return TransitionAsync(
            documentId,
            AuditActions.DocumentReturned,
            (document, _, userId, now) =>
            {
                var approval = Approval.Create(document.Id, ApprovalDecision.Returned, command.Comment, userId, now);
                document.Return();
                return approval;
            },
            cancellationToken);
    }

    /// <summary>
    /// Loads the document tracked (its row version guards the change), counts pending suggestions, applies
    /// the step and writes the approval row and the audit event in one transaction.
    /// </summary>
    private async Task<Result<WorkflowDto>> TransitionAsync(
        int documentId,
        string action,
        Func<Document, int, string, DateTime, Approval?> step,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("A workflow step requires a signed-in user.");
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null)
        {
            return Result.NotFound<WorkflowDto>();
        }

        var from = document.Status;
        var pending = await db.Suggestions.CountAsync(s => s.DocumentId == documentId && s.Status == SuggestionStatus.Pending, cancellationToken);

        Approval? approval;
        try
        {
            approval = step(document, pending, userId, clock.UtcNow);
        }
        catch (WorkflowException ex)
        {
            return Result.Conflict<WorkflowDto>("This step is not possible now", ex.Message);
        }
        catch (DomainValidationException ex)
        {
            return Result.Invalid<WorkflowDto>(ex.Errors);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (approval is not null)
        {
            db.Approvals.Add(approval);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Conflict<WorkflowDto>();
        }

        // The comment stays in the Approvals table: a supervisor may quote the document in it.
        await auditLog.AppendAsync(
            new AuditRecord(
                action,
                AuditEntityTypes.Document,
                documentId.ToString(CultureInfo.InvariantCulture),
                document.RequestId,
                documentId,
                new
                {
                    from = from.ToString(),
                    to = document.Status.ToString(),
                    approvalId = approval?.Id,
                    hasComment = approval?.Comment is not null,
                    commentLength = approval?.Comment?.Length,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result.Ok(await ReadAsync(document, cancellationToken));
    }

    private async Task<WorkflowDto> ReadAsync(Document document, CancellationToken cancellationToken)
    {
        var pending = await db.Suggestions.CountAsync(s => s.DocumentId == document.Id && s.Status == SuggestionStatus.Pending, cancellationToken);

        var approvals = await db.Approvals.AsNoTracking()
            .Where(a => a.DocumentId == document.Id)
            .OrderByDescending(a => a.DecidedAtUtc)
            .ThenByDescending(a => a.Id)
            .ToListAsync(cancellationToken);

        var exports = await db.DocumentExports.AsNoTracking()
            .Where(e => e.DocumentId == document.Id)
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenByDescending(e => e.Id)
            .ToListAsync(cancellationToken);

        var userIds = approvals.Select(a => a.DecidedByUserId)
            .Concat(exports.Select(e => e.CreatedByUserId))
            .Append(document.SubmittedByUserId)
            .OfType<string>()
            .Distinct()
            .ToList();
        var names = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName, cancellationToken);

        var isSupervisor = currentUser.Role == Roles.Supervisor;
        var latestExportId = exports.FirstOrDefault(e => e.VerificationPassed)?.Id;
        string? cannotApprove = null;
        if (isSupervisor && Document.CanApprove(document.Status) && options.Value.RequireSeparateApprover && document.SubmittedByUserId == currentUser.UserId)
        {
            cannotApprove = "You submitted this review, so another supervisor must approve it.";
        }

        return new WorkflowDto(
            document.Id,
            document.Status,
            document.SubmittedByUserId is { } submitter ? names.GetValueOrDefault(submitter) : null,
            document.SubmittedAtUtc is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
            pending,
            Document.CanSubmit(document.Status) && pending == 0,
            isSupervisor && Document.CanApprove(document.Status) && pending == 0 && cannotApprove is null,
            cannotApprove,
            isSupervisor && Document.CanReturn(document.Status),
            isSupervisor && Document.CanExport(document.Status) && pending == 0,
            approvals.Select(a => new ApprovalDto(
                a.Id,
                a.Decision,
                a.Comment,
                names.GetValueOrDefault(a.DecidedByUserId),
                DateTime.SpecifyKind(a.DecidedAtUtc, DateTimeKind.Utc))).ToList(),
            exports.Select(e => new ExportSummaryDto(
                e.Id,
                e.VerificationPassed,
                CanDownload(e, document.Status, latestExportId),
                e.RedactionCount,
                e.SizeBytes,
                e.Sha256,
                names.GetValueOrDefault(e.CreatedByUserId),
                DateTime.SpecifyKind(e.CreatedAtUtc, DateTimeKind.Utc))).ToList());
    }

    /// <summary>
    /// Only the latest export that passed, and only while the document is Exported: a return withdraws it, and
    /// the next approval needs a new export. A later failed attempt does not withdraw an earlier good file.
    /// </summary>
    internal static bool CanDownload(DocumentExport export, DocumentStatus status, long? latestExportId) =>
        export.VerificationPassed && export.StorageKey is not null && status == DocumentStatus.Exported && export.Id == latestExportId;
}
