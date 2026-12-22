namespace Redactor.Domain.Documents;

public enum ApprovalDecision
{
    Approved = 0,
    Returned = 1,
}

/// <summary>
/// A supervisor's decision on a submitted review. The rows are the document's approval history; the current
/// approval is the latest one, and only while the document is Approved or Exported (a return withdraws it).
/// </summary>
public sealed class Approval
{
    public const int CommentMaxLength = 1000;

    private Approval()
    {
    }

    public long Id { get; private set; }

    public int DocumentId { get; private set; }

    public ApprovalDecision Decision { get; private set; }

    /// <summary>
    /// Why, in the supervisor's words: required when returning. Stored here only, never in the audit log,
    /// because a supervisor may quote the document.
    /// </summary>
    public string? Comment { get; private set; }

    public string DecidedByUserId { get; private set; } = string.Empty;

    public DateTime DecidedAtUtc { get; private set; }

    public static Approval Create(int documentId, ApprovalDecision decision, string? comment, string userId, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!Enum.IsDefined(decision))
        {
            throw new ArgumentOutOfRangeException(nameof(decision), decision, "Unknown decision.");
        }

        var clean = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (decision == ApprovalDecision.Returned && clean is null)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>
            {
                [nameof(Comment)] = ["Say what the reviewer should change."],
            });
        }

        if (clean?.Length > CommentMaxLength)
        {
            throw new DomainValidationException(new Dictionary<string, string[]>
            {
                [nameof(Comment)] = [$"Keep the comment under {CommentMaxLength} characters."],
            });
        }

        return new Approval
        {
            DocumentId = documentId,
            Decision = decision,
            Comment = clean,
            DecidedByUserId = userId,
            DecidedAtUtc = nowUtc,
        };
    }
}
