using Redactor.Application.Common;
using Redactor.Domain.Requests;

namespace Redactor.Application.Requests;

public interface IRecordsRequestService
{
    Task<PagedResult<RecordsRequestDto>> ListAsync(RequestListQuery query, CancellationToken cancellationToken = default);

    Task<Result<RecordsRequestDto>> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<Result<RecordsRequestDto>> CreateAsync(CreateRequestCommand command, CancellationToken cancellationToken = default);

    /// <summary>Returns Conflict when <see cref="UpdateRequestCommand.RowVersion"/> is stale.</summary>
    Task<Result<RecordsRequestDto>> UpdateAsync(int id, UpdateRequestCommand command, CancellationToken cancellationToken = default);
}

public sealed record RequestListQuery(RequestStatus? Status = null, int? Page = null, int? PageSize = null);

public sealed record CreateRequestCommand(string Description, DateOnly ReceivedDate);

/// <param name="RowVersion">Base64 concurrency token from the last read.</param>
public sealed record UpdateRequestCommand(string Description, DateOnly ReceivedDate, RequestStatus Status, string RowVersion);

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
    string RowVersion);
