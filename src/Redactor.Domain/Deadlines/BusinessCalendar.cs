namespace Redactor.Domain.Deadlines;

/// <summary>Business days: weekdays that are not holidays.</summary>
public sealed class BusinessCalendar
{
    // Ten years of consecutive closures would mean the holiday table is broken, not that a deadline is that far away.
    private const int MaxDaysToSearch = 3660;

    private readonly HashSet<DateOnly> _holidays;

    public BusinessCalendar(IEnumerable<DateOnly> holidays)
    {
        ArgumentNullException.ThrowIfNull(holidays);
        _holidays = [.. holidays];
    }

    public static BusinessCalendar WeekendsOnly { get; } = new([]);

    public bool IsHoliday(DateOnly date) => _holidays.Contains(date);

    public bool IsBusinessDay(DateOnly date) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_holidays.Contains(date);

    /// <summary>The date itself when it is a business day, otherwise the next business day.</summary>
    public DateOnly OnOrNextBusinessDay(DateOnly date)
    {
        for (var i = 0; i < MaxDaysToSearch; i++)
        {
            if (IsBusinessDay(date))
            {
                return date;
            }

            date = date.AddDays(1);
        }

        throw new InvalidOperationException("No business day found; check the holiday table.");
    }

    /// <summary>Counts <paramref name="days"/> business days after <paramref name="start"/> (which is not counted).</summary>
    public DateOnly AddBusinessDays(DateOnly start, int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);

        var date = start;
        for (var counted = 0; counted < days;)
        {
            date = OnOrNextBusinessDay(date.AddDays(1));
            counted++;
        }

        return date;
    }
}
