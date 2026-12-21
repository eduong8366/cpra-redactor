namespace Redactor.Domain.Requests;

/// <summary>
/// A CPRA request received by the agency. Deadline fields are added with the deadline engine (S3).
/// </summary>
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

    public string CreatedByUserId { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

#pragma warning disable CA1819 // EF Core maps the SQL rowversion column to a byte array.
    public byte[] RowVersion { get; private set; } = [];
#pragma warning restore CA1819

    /// <param name="today">The current date in the agency's time zone.</param>
    public static RecordsRequest Create(
        string requestNumber,
        string description,
        DateOnly receivedDate,
        string createdByUserId,
        DateOnly today,
        DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);

        var cleanDescription = Validate(description, receivedDate, RequestStatus.Open, today);

        return new RecordsRequest
        {
            RequestNumber = requestNumber,
            Description = cleanDescription,
            ReceivedDate = receivedDate,
            Status = RequestStatus.Open,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
    }

    /// <summary>Applies an edit and returns the names of the fields that changed.</summary>
    public IReadOnlyList<string> Update(
        string description,
        DateOnly receivedDate,
        RequestStatus status,
        DateOnly today,
        DateTime nowUtc)
    {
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
