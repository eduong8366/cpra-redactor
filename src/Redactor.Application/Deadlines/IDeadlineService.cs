using Redactor.Application.Common;
using Redactor.Domain.Deadlines;

namespace Redactor.Application.Deadlines;

/// <summary>Deadline rules, the holiday calendar and deadline calculations.</summary>
public interface IDeadlineService
{
    /// <summary>Deadlines under the rule in force on <paramref name="receivedDate"/>, with the current holidays.</summary>
    Task<DeadlineDates?> CalculateAsync(DateOnly receivedDate, CancellationToken cancellationToken = default);

    /// <summary>The calculation explained: the rule used and the holidays it skipped.</summary>
    Task<Result<DeadlinePreviewDto>> PreviewAsync(DateOnly receivedDate, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeadlineRuleDto>> ListRulesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HolidayDto>> ListHolidaysAsync(int year, CancellationToken cancellationToken = default);

    /// <summary>Returns Conflict when the date is already a holiday.</summary>
    Task<Result<HolidayDto>> AddHolidayAsync(AddHolidayCommand command, CancellationToken cancellationToken = default);

    Task<Result<HolidayDto>> RemoveHolidayAsync(DateOnly holidayDate, CancellationToken cancellationToken = default);
}

public sealed record AddHolidayCommand(DateOnly Date, string Name);

public sealed record HolidayDto(DateOnly Date, string Name);

public sealed record DeadlineRuleDto(
    int Id,
    string Code,
    DateOnly EffectiveFrom,
    int InitialDays,
    int ExtensionDays,
    DayType DayType,
    string Citation,
    string? Notes)
{
    public static DeadlineRuleDto From(DeadlineRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new(rule.Id, rule.Code, rule.EffectiveFrom, rule.InitialDays, rule.ExtensionDays, rule.DayType, rule.Citation, rule.Notes);
    }
}

/// <param name="HolidaysSkipped">Holidays on weekdays between the received date and <paramref name="DueIfExtended"/>.</param>
public sealed record DeadlinePreviewDto(
    DeadlineRuleDto Rule,
    DateOnly ReceivedDate,
    DateOnly DeterminationDueDate,
    DateOnly DueIfExtended,
    IReadOnlyList<HolidayDto> HolidaysSkipped);

/// <summary>An extension preview for an existing request.</summary>
/// <param name="CannotExtendReason">Why it cannot be extended today; null when it can.</param>
public sealed record RequestDeadlinePreviewDto(
    int RequestId,
    DeadlinePreviewDto Calculation,
    DateOnly DeterminationDueDate,
    DateOnly? ExtendedDueDate,
    bool CanExtend,
    string? CannotExtendReason);
