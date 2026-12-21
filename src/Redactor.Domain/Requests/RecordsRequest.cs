using Redactor.Domain.Deadlines;

namespace Redactor.Domain.Requests;

/// <summary>A CPRA request received by the agency, with its determination deadline.</summary>
public sealed class RecordsRequest
{
    public const int DescriptionMaxLength = 2000;
    public const int RequestNumberMaxLength = 32;

    /// <summary>Received dates before this are treated as typing errors.</summary>
    public static readonly DateOnly EarliestReceivedDate = new(2000, 1, 1);

    private RecordsRequest()
    {
    }

    public int Id { get; private set; }

    public string RequestNumber { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public DateOnly ReceivedDate { get; private set; }

    public RequestStatus Status { get; private set; }

    /// <summary>The rule in force on the received date.</summary>
    public int DeadlineRuleId { get; private set; }

    /// <summary>The original deadline for the determination (Gov. Code §7922.535(a)).</summary>
    public DateOnly DeterminationDueDate { get; private set; }

    /// <summary>Set when an extension has been granted (§7922.535(b)).</summary>
    public DateOnly? ExtendedDueDate { get; private set; }

    public ExtensionReason? ExtensionReason { get; private set; }

    /// <summary>The agency-local date on which the extension was granted.</summary>
    public DateOnly? ExtendedOn { get; private set; }

    /// <summary>The deadline in force: the extended one if there is one. Stored so lists can filter and sort on it.</summary>
    public DateOnly DueDate { get; private set; }

    public bool IsExtended => ExtendedDueDate is not null;

    public string CreatedByUserId { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

#pragma warning disable CA1819 // EF Core maps the SQL rowversion column to a byte array.
    public byte[] RowVersion { get; private set; } = [];
#pragma warning restore CA1819

    /// <param name="deadline">Deadlines for <paramref name="receivedDate"/> under the rule in force on it.</param>
    /// <param name="today">The current date in the agency's time zone.</param>
    public static RecordsRequest Create(
        string requestNumber,
        string description,
        DateOnly receivedDate,
        DeadlineDates deadline,
        string createdByUserId,
        DateOnly today,
        DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);
        ArgumentNullException.ThrowIfNull(deadline);

        var cleanDescription = Validate(description, receivedDate, RequestStatus.Open, today);

        var request = new RecordsRequest
        {
            RequestNumber = requestNumber,
            Description = cleanDescription,
            ReceivedDate = receivedDate,
            Status = RequestStatus.Open,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        request.ApplyDeadline(deadline);
        return request;
    }

    /// <summary>Applies an edit and returns the names of the fields that changed.</summary>
    /// <param name="deadlineFor">Called after validation, only when the received date changes.</param>
    public IReadOnlyList<string> Update(
        string description,
        DateOnly receivedDate,
        RequestStatus status,
        Func<DateOnly, DeadlineDates> deadlineFor,
        DateOnly today,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(deadlineFor);
        var cleanDescription = Validate(description, receivedDate, status, today);

        var changed = new List<string>();
        if (cleanDescription != Description)
        {
            Description = cleanDescription;
            changed.Add(nameof(Description));
        }

        if (receivedDate != ReceivedDate)
        {
            ReceivedDate = receivedDate;
            changed.Add(nameof(ReceivedDate));
            changed.AddRange(ApplyDeadline(deadlineFor(receivedDate)));
        }

        if (status != Status)
        {
            Status = status;
            changed.Add(nameof(Status));
        }

        if (changed.Count > 0)
        {
            UpdatedAtUtc = nowUtc;
        }

        return changed;
    }

    /// <summary>Why an extension cannot be granted today, or null when it can.</summary>
    public string? ExtensionBlocker(DateOnly today)
    {
        if (Status == RequestStatus.Closed)
        {
            return "A closed request cannot be extended.";
        }

        if (IsExtended)
        {
            return "This request has already been extended. The statute allows one extension of up to the full period.";
        }

        if (today > DeterminationDueDate)
        {
            return $"The extension notice had to be sent by the original deadline, {DeterminationDueDate:MMMM d, yyyy}.";
        }

        return null;
    }

    /// <summary>Grants the extension. <paramref name="deadline"/> is the current calculation for this request.</summary>
    public void Extend(ExtensionReason reason, DeadlineDates deadline, DateOnly today, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(deadline);

        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(reason))
        {
            errors[nameof(ExtensionReason)] = ["Choose the unusual circumstance that requires more time."];
        }

        if (ExtensionBlocker(today) is { } blocker)
        {
            errors["Extension"] = [blocker];
        }

        if (errors.Count > 0)
        {
            throw new DomainValidationException(errors);
        }

        ExtendedDueDate = deadline.DueIfExtended;
        ExtensionReason = reason;
        ExtendedOn = today;
        DueDate = deadline.DueIfExtended;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Days from <paramref name="today"/> to the deadline in force (negative when overdue).</summary>
    public int DaysRemaining(DateOnly today) => DueDate.DayNumber - today.DayNumber;

    /// <summary>Returns the field errors for the given input; empty when it is valid.</summary>
    public static IReadOnlyDictionary<string, string[]> ValidateFields(
        string? description,
        DateOnly receivedDate,
        RequestStatus status,
        DateOnly today)
    {
        var errors = new Dictionary<string, string[]>();
        var clean = description?.Trim() ?? string.Empty;

        if (clean.Length == 0)
        {
            errors[nameof(Description)] = ["Enter a description of the records requested."];
        }
        else if (clean.Length > DescriptionMaxLength)
        {
            errors[nameof(Description)] = [$"The description must be {DescriptionMaxLength} characters or fewer."];
        }

        if (receivedDate > today)
        {
            errors[nameof(ReceivedDate)] = ["The received date cannot be in the future."];
        }
        else if (receivedDate < EarliestReceivedDate)
        {
            errors[nameof(ReceivedDate)] = [$"The received date must be on or after {EarliestReceivedDate:yyyy-MM-dd}."];
        }

        if (!Enum.IsDefined(status))
        {
            errors[nameof(Status)] = ["Choose a valid status."];
        }

        return errors;
    }

    /// <summary>Sets the deadline fields and returns the names of those that changed.</summary>
    private List<string> ApplyDeadline(DeadlineDates deadline)
    {
        var changed = new List<string>();
        if (deadline.RuleId != DeadlineRuleId)
        {
            DeadlineRuleId = deadline.RuleId;
            changed.Add(nameof(DeadlineRuleId));
        }

        if (deadline.DeterminationDue != DeterminationDueDate)
        {
            DeterminationDueDate = deadline.DeterminationDue;
            changed.Add(nameof(DeterminationDueDate));
        }

        if (IsExtended && deadline.DueIfExtended != ExtendedDueDate)
        {
            ExtendedDueDate = deadline.DueIfExtended;
            changed.Add(nameof(ExtendedDueDate));
        }

        DueDate = ExtendedDueDate ?? DeterminationDueDate;
        return changed;
    }

    private static string Validate(string? description, DateOnly receivedDate, RequestStatus status, DateOnly today)
    {
        var errors = ValidateFields(description, receivedDate, status, today);
        if (errors.Count > 0)
        {
            throw new DomainValidationException(errors);
        }

        return description!.Trim();
    }
}
