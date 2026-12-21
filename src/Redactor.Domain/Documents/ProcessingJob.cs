namespace Redactor.Domain.Documents;

public enum ProcessingJobType
{
    /// <summary>Extract the canonical text and boxes. Detection joins this job from S6.</summary>
    ExtractText = 0,
}

public enum ProcessingJobStatus
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
}

/// <summary>
/// A row in the database-backed work queue. A worker claims a due job by setting it Running with a lease;
/// if the worker dies, the lease runs out and another worker can claim it.
/// </summary>
public sealed class ProcessingJob
{
    public const int LastErrorMaxLength = 500;

    private ProcessingJob()
    {
    }

    public long Id { get; private set; }

    public int DocumentId { get; private set; }

    public ProcessingJobType Type { get; private set; }

    public ProcessingJobStatus Status { get; private set; }

    /// <summary>How many times a worker has claimed the job.</summary>
    public int Attempts { get; private set; }

    public DateTime NextAttemptAtUtc { get; private set; }

    /// <summary>While Running: when the claim expires.</summary>
    public DateTime? LockedUntilUtc { get; private set; }

    /// <summary>The exception type of the last failure. Never a message, which could quote document text.</summary>
    public string? LastError { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public static ProcessingJob Create(int documentId, ProcessingJobType type, DateTime nowUtc) => new()
    {
        DocumentId = documentId,
        Type = type,
        Status = ProcessingJobStatus.Pending,
        NextAttemptAtUtc = nowUtc,
        CreatedAtUtc = nowUtc,
    };

    public void Succeed(DateTime nowUtc)
    {
        Status = ProcessingJobStatus.Succeeded;
        LockedUntilUtc = null;
        LastError = null;
        CompletedAtUtc = nowUtc;
    }

    /// <summary>Records a failure and schedules a retry, or gives up after <paramref name="maxAttempts"/>.</summary>
    /// <returns>True when the job will be retried.</returns>
    public bool FailAttempt(string error, int maxAttempts, DateTime nowUtc)
    {
        LastError = error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength];
        LockedUntilUtc = null;

        if (Attempts < maxAttempts)
        {
            Status = ProcessingJobStatus.Pending;
            NextAttemptAtUtc = nowUtc + RetryDelay(Attempts);
            return true;
        }

        Status = ProcessingJobStatus.Failed;
        CompletedAtUtc = nowUtc;
        return false;
    }

    /// <summary>Gives up without retrying: the input itself is the problem.</summary>
    public void FailPermanently(string error, DateTime nowUtc)
    {
        LastError = error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength];
        LockedUntilUtc = null;
        Status = ProcessingJobStatus.Failed;
        CompletedAtUtc = nowUtc;
    }

    /// <summary>10 s, 40 s, 90 s, …</summary>
    public static TimeSpan RetryDelay(int attempts) => TimeSpan.FromSeconds(10 * attempts * attempts);
}
