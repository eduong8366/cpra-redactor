using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Application.Deadlines;
using Redactor.Domain;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Deadlines;

public sealed class DeadlineService(RedactorDbContext db, IAuditLog auditLog) : IDeadlineService
{
    /// <summary>
    /// Holidays are loaded for this many days after the received date. A full extension is 24 business days,
    /// about five weeks; a year leaves room for any realistic run of closures.
    /// </summary>
    private const int HolidayWindowDays = 366;

    private static readonly DateOnly LatestDate = DateOnly.MaxValue.AddDays(-HolidayWindowDays - 1);

    public async Task<DeadlineDates?> CalculateAsync(DateOnly receivedDate, CancellationToken cancellationToken = default)
    {
        if (receivedDate > LatestDate)
        {
            return null;
        }

        var (rule, calendar, _) = await LoadAsync(receivedDate, cancellationToken);
        return rule is null ? null : DeadlineCalculator.Calculate(rule, receivedDate, calendar);
    }

    public async Task<Result<DeadlinePreviewDto>> PreviewAsync(DateOnly receivedDate, CancellationToken cancellationToken = default)
    {
        if (receivedDate < RecordsRequest.EarliestReceivedDate || receivedDate > LatestDate)
        {
            return Result.Invalid<DeadlinePreviewDto>(new Dictionary<string, string[]>
            {
                [nameof(RecordsRequest.ReceivedDate)] = [$"The received date must be on or after {RecordsRequest.EarliestReceivedDate:yyyy-MM-dd}."],
            });
        }

        var (rule, calendar, holidays) = await LoadAsync(receivedDate, cancellationToken);
        if (rule is null)
        {
            return Result.Invalid<DeadlinePreviewDto>(new Dictionary<string, string[]>
            {
                [nameof(RecordsRequest.ReceivedDate)] = ["No deadline rule covers this received date."],
            });
        }

        var dates = DeadlineCalculator.Calculate(rule, receivedDate, calendar);
        var skipped = holidays
            .Where(h => h.Date > receivedDate && h.Date <= dates.DueIfExtended)
            .Where(h => h.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(h => new HolidayDto(h.Date, h.Name))
            .ToList();

        return Result.Ok(new DeadlinePreviewDto(
            DeadlineRuleDto.From(rule), receivedDate, dates.DeterminationDue, dates.DueIfExtended, skipped));
    }

    public async Task<IReadOnlyList<DeadlineRuleDto>> ListRulesAsync(CancellationToken cancellationToken = default)
    {
        var rules = await db.DeadlineRules.AsNoTracking().OrderBy(r => r.EffectiveFrom).ToListAsync(cancellationToken);
        return rules.Select(DeadlineRuleDto.From).ToList();
    }

    public async Task<IReadOnlyList<HolidayDto>> ListHolidaysAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year is < 1 or > 9998)
        {
            return [];
        }

        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        return await db.Holidays.AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .OrderBy(h => h.Date)
            .Select(h => new HolidayDto(h.Date, h.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<HolidayDto>> AddHolidayAsync(AddHolidayCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        Holiday holiday;
        try
        {
            holiday = new Holiday(command.Date, command.Name);
        }
        catch (DomainValidationException ex)
        {
            return Result.Invalid<HolidayDto>(ex.Errors);
        }

        if (await db.Holidays.AnyAsync(h => h.Date == command.Date, cancellationToken))
        {
            return Result.Conflict<HolidayDto>();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Holidays.Add(holiday);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2627 or 2601 })
        {
            // Someone added the same date between the check and the insert.
            return Result.Conflict<HolidayDto>();
        }

        await auditLog.AppendAsync(
            new AuditRecord(AuditActions.HolidayAdded, AuditEntityTypes.Holiday, ToId(holiday.Date), Details: new { date = holiday.Date, holiday.Name }),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Ok(new HolidayDto(holiday.Date, holiday.Name));
    }

    public async Task<Result<HolidayDto>> RemoveHolidayAsync(DateOnly holidayDate, CancellationToken cancellationToken = default)
    {
        var holiday = await db.Holidays.FirstOrDefaultAsync(h => h.Date == holidayDate, cancellationToken);
        if (holiday is null)
        {
            return Result.NotFound<HolidayDto>();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Holidays.Remove(holiday);
        await db.SaveChangesAsync(cancellationToken);
        await auditLog.AppendAsync(
            new AuditRecord(AuditActions.HolidayRemoved, AuditEntityTypes.Holiday, ToId(holiday.Date), Details: new { date = holiday.Date, holiday.Name }),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Ok(new HolidayDto(holiday.Date, holiday.Name));
    }

    private static string ToId(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<(DeadlineRule? Rule, BusinessCalendar Calendar, List<Holiday> Holidays)> LoadAsync(
        DateOnly receivedDate, CancellationToken cancellationToken)
    {
        var rules = await db.DeadlineRules.AsNoTracking().ToListAsync(cancellationToken);
        var rule = DeadlineCalculator.SelectRule(rules, receivedDate);

        var until = receivedDate.AddDays(HolidayWindowDays);
        var holidays = await db.Holidays.AsNoTracking()
            .Where(h => h.Date > receivedDate && h.Date <= until)
            .OrderBy(h => h.Date)
            .ToListAsync(cancellationToken);

        return (rule, new BusinessCalendar(holidays.Select(h => h.Date)), holidays);
    }
}
