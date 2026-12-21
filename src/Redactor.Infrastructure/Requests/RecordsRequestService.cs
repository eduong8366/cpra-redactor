using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Requests;
using Redactor.Domain;
using Redactor.Domain.Requests;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Requests;

public sealed class RecordsRequestService(
    RedactorDbContext db,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock) : IRecordsRequestService
{
    public async Task<PagedResult<RecordsRequestDto>> ListAsync(RequestListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);

        var requests = db.RecordsRequests.AsNoTracking();
        if (query.Status is { } status)
        {
            requests = requests.Where(r => r.Status == status);
        }

        var total = await requests.CountAsync(cancellationToken);
        var items = await Project(requests
                .OrderByDescending(r => r.ReceivedDate)
                .ThenByDescending(r => r.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize))
            .ToListAsync(cancellationToken);

        return new PagedResult<RecordsRequestDto>(items.Select(ToDto).ToList(), page, pageSize, total);
    }

    public async Task<Result<RecordsRequestDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var row = await Project(db.RecordsRequests.AsNoTracking().Where(r => r.Id == id))
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? Result.NotFound<RecordsRequestDto>() : Result.Ok(ToDto(row));
    }

    public async Task<Result<RecordsRequestDto>> CreateAsync(CreateRequestCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Creating a request requires a signed-in user.");

        // Validate before drawing a number, so rejected input does not leave gaps in the numbering.
        var errors = RecordsRequest.ValidateFields(command.Description, command.ReceivedDate, RequestStatus.Open, clock.Today);
        if (errors.Count > 0)
        {
            return Result.Invalid<RecordsRequestDto>(errors);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Sequence values are not transactional, so a failed save can still skip a number.
        // Materialized without composition: SQL Server rejects NEXT VALUE FOR inside the subquery that
        // SingleAsync would wrap around it.
        var next = (await db.Database
            .SqlQueryRaw<long>($"SELECT NEXT VALUE FOR dbo.{RedactorDbContext.RequestNumberSequence} AS Value")
            .ToListAsync(cancellationToken)).Single();
        var requestNumber = string.Create(CultureInfo.InvariantCulture, $"R-{clock.Today.Year}-{next:D5}");

        var request = RecordsRequest.Create(requestNumber, command.Description, command.ReceivedDate, userId, clock.Today, clock.UtcNow);

        db.RecordsRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.RequestCreated,
                AuditEntityTypes.RecordsRequest,
                request.Id.ToString(CultureInfo.InvariantCulture),
                RequestId: request.Id,
                Details: new { request.RequestNumber, receivedDate = request.ReceivedDate }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(request.Id, cancellationToken);
    }

    public async Task<Result<RecordsRequestDto>> UpdateAsync(int id, UpdateRequestCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!TryDecodeRowVersion(command.RowVersion, out var rowVersion))
        {
            return Result.Invalid<RecordsRequestDto>(new Dictionary<string, string[]>
            {
                [nameof(command.RowVersion)] = ["The concurrency token is missing or malformed. Reload the request and try again."],
            });
        }

        var request = await db.RecordsRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null)
        {
            return Result.NotFound<RecordsRequestDto>();
        }

        if (!request.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return Result.Conflict<RecordsRequestDto>();
        }

        var previousStatus = request.Status;
        IReadOnlyList<string> changed;
        try
        {
            changed = request.Update(command.Description, command.ReceivedDate, command.Status, clock.Today, clock.UtcNow);
        }
        catch (DomainValidationException ex)
        {
            return Result.Invalid<RecordsRequestDto>(ex.Errors);
        }

        if (changed.Count == 0)
        {
            return await GetAsync(id, cancellationToken);
        }

        // The database re-checks the token on save, which catches an edit that lands between the read and the write.
        db.Entry(request).Property(r => r.RowVersion).OriginalValue = rowVersion;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Conflict<RecordsRequestDto>();
        }

        // Field names and status values only: the description itself is not copied into the log.
        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.RequestUpdated,
                AuditEntityTypes.RecordsRequest,
                request.Id.ToString(CultureInfo.InvariantCulture),
                RequestId: request.Id,
                Details: new
                {
                    fields = changed,
                    statusFrom = changed.Contains(nameof(RecordsRequest.Status)) ? previousStatus.ToString() : null,
                    statusTo = changed.Contains(nameof(RecordsRequest.Status)) ? request.Status.ToString() : null,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    private static bool TryDecodeRowVersion(string? value, out byte[] rowVersion)
    {
        rowVersion = [];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var buffer = new byte[8];
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written != 8)
        {
            return false;
        }

        rowVersion = buffer;
        return true;
    }

    private IQueryable<RequestRow> Project(IQueryable<RecordsRequest> requests) =>
        requests.Select(r => new RequestRow(
            r,
            db.Users.Where(u => u.Id == r.CreatedByUserId).Select(u => u.UserName).FirstOrDefault()));

    private static RecordsRequestDto ToDto(RequestRow row) => new(
        row.Request.Id,
        row.Request.RequestNumber,
        row.Request.Description,
        row.Request.ReceivedDate,
        row.Request.Status,
        row.Request.CreatedByUserId,
        row.CreatedByUserName,
        DateTime.SpecifyKind(row.Request.CreatedAtUtc, DateTimeKind.Utc),
        DateTime.SpecifyKind(row.Request.UpdatedAtUtc, DateTimeKind.Utc),
        Convert.ToBase64String(row.Request.RowVersion));

    private sealed record RequestRow(RecordsRequest Request, string? CreatedByUserName);
}
