using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Deadlines;
using Redactor.Application.Requests;
using Redactor.Domain;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Requests;

public sealed class RecordsRequestService(
    RedactorDbContext db,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IAgencyClock clock,
    IDeadlineService deadlines) : IRecordsRequestService
{
    public async Task<PagedResult<RecordsRequestDto>> ListAsync(RequestListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var today = clock.Today;

        var requests = db.RecordsRequests.AsNoTracking();
        if (query.Status is { } status)
        {
            requests = requests.Where(r => r.Status == status);
        }

        if (query.Deadline is { } deadline)
        {
            requests = requests.Where(r => r.Status != RequestStatus.Closed);
            requests = deadline switch
            {
                DeadlineFilter.DueSoon => requests.Where(r => r.DueDate >= today && r.DueDate <= today.AddDays(RequestListQuery.DueSoonDays)),
                DeadlineFilter.Overdue => requests.Where(r => r.DueDate < today),
                _ => requests.Where(_ => false),
            };
        }

        var ordered = query.Deadline is null
            ? requests.OrderByDescending(r => r.ReceivedDate).ThenByDescending(r => r.Id)
            : requests.OrderBy(r => r.DueDate).ThenBy(r => r.Id);

        var total = await requests.CountAsync(cancellationToken);
        var items = await Project(ordered.Skip((page - 1) * pageSize).Take(pageSize))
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

        if (await deadlines.CalculateAsync(command.ReceivedDate, cancellationToken) is not { } deadline)
        {
            return NoRule();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Sequence values are not transactional, so a failed save can still skip a number.
        // Materialized without composition: SQL Server rejects NEXT VALUE FOR inside the subquery that
        // SingleAsync would wrap around it.
        var next = (await db.Database
            .SqlQueryRaw<long>($"SELECT NEXT VALUE FOR dbo.{RedactorDbContext.RequestNumberSequence} AS Value")
            .ToListAsync(cancellationToken)).Single();
        var requestNumber = string.Create(CultureInfo.InvariantCulture, $"R-{clock.Today.Year}-{next:D5}");

        var request = RecordsRequest.Create(
            requestNumber, command.Description, command.ReceivedDate, deadline, userId, clock.Today, clock.UtcNow);

        db.RecordsRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.RequestCreated,
                AuditEntityTypes.RecordsRequest,
                ToId(request.Id),
                RequestId: request.Id,
                Details: new
                {
                    request.RequestNumber,
                    receivedDate = request.ReceivedDate,
                    deadlineRuleId = request.DeadlineRuleId,
                    determinationDueDate = request.DeterminationDueDate,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(request.Id, cancellationToken);
    }

    public async Task<Result<RecordsRequestDto>> UpdateAsync(int id, UpdateRequestCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!TryDecodeRowVersion(command.RowVersion, out var rowVersion))
        {
            return MalformedRowVersion();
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

        // Calculated up front because the entity's callback is synchronous. Only a plausible new date is
        // looked up; the entity rejects the rest before it calls back.
        DeadlineDates? newDeadline = null;
        if (command.ReceivedDate != request.ReceivedDate && command.ReceivedDate >= RecordsRequest.EarliestReceivedDate && command.ReceivedDate <= clock.Today)
        {
            newDeadline = await deadlines.CalculateAsync(command.ReceivedDate, cancellationToken);
            if (newDeadline is null)
            {
                return NoRule();
            }
        }

        var previousStatus = request.Status;
        IReadOnlyList<string> changed;
        try
        {
            changed = request.Update(
                command.Description,
                command.ReceivedDate,
                command.Status,
                _ => newDeadline ?? throw new InvalidOperationException("The deadline was not calculated for the new received date."),
                clock.Today,
                clock.UtcNow);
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

        // Field names, statuses and dates only: the description itself is not copied into the log.
        var deadlineChanged = changed.Contains(nameof(RecordsRequest.DeterminationDueDate)) || changed.Contains(nameof(RecordsRequest.ExtendedDueDate));
        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.RequestUpdated,
                AuditEntityTypes.RecordsRequest,
                ToId(request.Id),
                RequestId: request.Id,
                Details: new
                {
                    fields = changed,
                    statusFrom = changed.Contains(nameof(RecordsRequest.Status)) ? previousStatus.ToString() : null,
                    statusTo = changed.Contains(nameof(RecordsRequest.Status)) ? request.Status.ToString() : null,
                    dueDate = deadlineChanged ? request.DueDate : (DateOnly?)null,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<Result<RecordsRequestDto>> ExtendAsync(int id, ExtendDeadlineCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!TryDecodeRowVersion(command.RowVersion, out var rowVersion))
        {
            return MalformedRowVersion();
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

        var deadline = await deadlines.CalculateAsync(request.ReceivedDate, cancellationToken)
            ?? throw new InvalidOperationException($"No deadline rule covers request {request.Id}.");

        try
        {
            request.Extend(command.Reason, deadline, clock.Today, clock.UtcNow);
        }
        catch (DomainValidationException ex)
        {
            return Result.Invalid<RecordsRequestDto>(ex.Errors);
        }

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

        await auditLog.AppendAsync(
            new AuditRecord(
                AuditActions.RequestExtended,
                AuditEntityTypes.RecordsRequest,
                ToId(request.Id),
                RequestId: request.Id,
                Details: new
                {
                    reason = request.ExtensionReason?.ToString(),
                    determinationDueDate = request.DeterminationDueDate,
                    extendedDueDate = request.ExtendedDueDate,
                }),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<Result<RequestDeadlinePreviewDto>> PreviewDeadlineAsync(int id, CancellationToken cancellationToken = default)
    {
        var request = await db.RecordsRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null)
        {
            return Result.NotFound<RequestDeadlinePreviewDto>();
        }

        var preview = await deadlines.PreviewAsync(request.ReceivedDate, cancellationToken);
        if (preview.Status != ResultStatus.Ok)
        {
            return Result.Invalid<RequestDeadlinePreviewDto>(preview.Errors);
        }

        var blocker = request.ExtensionBlocker(clock.Today);
        return Result.Ok(new RequestDeadlinePreviewDto(
            request.Id,
            preview.Value!,
            request.DeterminationDueDate,
            request.ExtendedDueDate,
            CanExtend: blocker is null,
            CannotExtendReason: blocker));
    }

    private static Result<RecordsRequestDto> NoRule() =>
        Result.Invalid<RecordsRequestDto>(new Dictionary<string, string[]>
        {
            [nameof(RecordsRequest.ReceivedDate)] = ["No deadline rule covers this received date."],
        });

    private static Result<RecordsRequestDto> MalformedRowVersion() =>
        Result.Invalid<RecordsRequestDto>(new Dictionary<string, string[]>
        {
            [nameof(UpdateRequestCommand.RowVersion)] = ["The concurrency token is missing or malformed. Reload the request and try again."],
        });

    private static string ToId(int id) => id.ToString(CultureInfo.InvariantCulture);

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
        from r in requests
        join rule in db.DeadlineRules on r.DeadlineRuleId equals rule.Id
        select new RequestRow(
            r,
            db.Users.Where(u => u.Id == r.CreatedByUserId).Select(u => u.UserName).FirstOrDefault(),
            rule.Code,
            rule.DayType,
            rule.Citation);

    private RecordsRequestDto ToDto(RequestRow row)
    {
        var r = row.Request;
        return new RecordsRequestDto(
            r.Id,
            r.RequestNumber,
            r.Description,
            r.ReceivedDate,
            r.Status,
            r.CreatedByUserId,
            row.CreatedByUserName,
            DateTime.SpecifyKind(r.CreatedAtUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(r.UpdatedAtUtc, DateTimeKind.Utc),
            Convert.ToBase64String(r.RowVersion),
            new RequestDeadlineDto(
                row.RuleCode,
                row.DayType,
                row.Citation,
                r.DeterminationDueDate,
                r.ExtendedDueDate,
                r.ExtensionReason,
                r.ExtendedOn,
                r.DueDate,
                r.Status == RequestStatus.Closed ? null : r.DaysRemaining(clock.Today)));
    }

    private sealed record RequestRow(RecordsRequest Request, string? CreatedByUserName, string RuleCode, DayType DayType, string Citation);
}
