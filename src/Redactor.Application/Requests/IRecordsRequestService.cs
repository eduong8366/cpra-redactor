using Redactor.Application.Common;
using Redactor.Application.Deadlines;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;

namespace Redactor.Application.Requests;

public interface IRecordsRequestService
{
    Task<PagedResult<RecordsRequestDto>> ListAsync(RequestListQuery query, CancellationToken cancellationToken = default);

    Task<Result<RecordsRequestDto>> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<Result<RecordsRequestDto>> CreateAsync(CreateRequestCommand command, CancellationToken cancellationToken = default);

    /// <summary>Returns Conflict when <see cref="UpdateRequestCommand.RowVersion"/> is stale.</summary>
    Task<Result<RecordsRequestDto>> UpdateAsync(int id, UpdateRequestCommand command, CancellationToken cancellationToken = default);

    /// <summary>Grants the one extension allowed by §7922.535(b). Returns Conflict when the row version is stale.</summary>
    Task<Result<RecordsRequestDto>> ExtendAsync(int id, ExtendDeadlineCommand command, CancellationToken cancellationToken = default);

    Task<Result<RequestDeadlinePreviewDto>> PreviewDeadlineAsync(int id, CancellationToken cancellationToken = default);
}

/// <summary>Deadline filters for the request list. Both leave out closed requests.</summary>
public enum DeadlineFilter
{
    /// <summary>Due today or within <see cref="RequestListQuery.DueSoonDays"/> days.</summary>
    DueSoon = 0,

    /// <summary>Past the deadline in force.</summary>
    Overdue = 1,
}

/// <param name="Deadline">When set, results are ordered by due date, soonest first.</param>
public sealed record RequestListQuery(
    RequestStatus? Status = null,
    int? Page = null,
    int? PageSize = null,
    DeadlineFilter? Deadline = null)
{
    public const int DueSoonDays = 3;
}

public sealed record CreateRequestCommand(string Description, DateOnly ReceivedDate);

/// <param name="RowVersion">Base64 concurrency token from the last read.</param>
public sealed record UpdateRequestCommand(string Description, DateOnly ReceivedDate, RequestStatus Status, string RowVersion);

/// <param name="RowVersion">Base64 concurrency token from the last read.</param>
public sealed record ExtendDeadlineCommand(ExtensionReason Reason, string RowVersion);

public sealed record RecordsRequestDto(
    int Id,
    string RequestNumber,
    string Description,
    DateOnly ReceivedDate,
    RequestStatus Status,
    string CreatedByUserId,
    string? CreatedByUserName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string RowVersion,
    RequestDeadlineDto Deadline);

/// <param name="DueDate">The deadline in force: the extended one if there is one.</param>
/// <param name="DaysRemaining">Calendar days from today to <paramref name="DueDate"/>, negative when overdue; null once closed.</param>
public sealed record RequestDeadlineDto(
    string RuleCode,
    DayType DayType,
    string Citation,
    DateOnly DeterminationDueDate,
    DateOnly? ExtendedDueDate,
    ExtensionReason? ExtensionReason,
    DateOnly? ExtendedOn,
    DateOnly DueDate,
    int? DaysRemaining);
