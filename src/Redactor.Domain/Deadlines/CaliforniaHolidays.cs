namespace Redactor.Domain.Deadlines;

public sealed record HolidayDefinition(DateOnly Date, string Name);

/// <summary>
/// The default holiday list: California state office closures (CalHR). A holiday on a Sunday is observed on
/// the Monday; one on a Saturday is not moved. Agencies review and edit the seeded rows (ADR 0005).
/// </summary>
public static class CaliforniaHolidays
{
    public static IReadOnlyList<HolidayDefinition> ForYear(int year)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1900);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9998);

        var thanksgiving = Nth(year, 11, DayOfWeek.Thursday, 4);

        return
        [
            Fixed(year, 1, 1, "New Year's Day"),
            new(Nth(year, 1, DayOfWeek.Monday, 3), "Martin Luther King Jr. Day"),
            Fixed(year, 2, 12, "Lincoln Day"),
            new(Nth(year, 2, DayOfWeek.Monday, 3), "Presidents' Day"),
            Fixed(year, 3, 31, "Cesar Chavez Day"),
            new(Last(year, 5, DayOfWeek.Monday), "Memorial Day"),
            Fixed(year, 7, 4, "Independence Day"),
            new(Nth(year, 9, DayOfWeek.Monday, 1), "Labor Day"),
            Fixed(year, 11, 11, "Veterans Day"),
            new(thanksgiving, "Thanksgiving Day"),
            new(thanksgiving.AddDays(1), "Day after Thanksgiving"),
            Fixed(year, 12, 25, "Christmas Day"),
        ];
    }

    private static HolidayDefinition Fixed(int year, int month, int day, string name)
    {
        var date = new DateOnly(year, month, day);
        return date.DayOfWeek == DayOfWeek.Sunday
            ? new HolidayDefinition(date.AddDays(1), $"{name} (observed)")
            : new HolidayDefinition(date, name);
    }

    private static DateOnly Nth(int year, int month, DayOfWeek day, int n)
    {
        var first = new DateOnly(year, month, 1);
        var offset = ((int)day - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + (7 * (n - 1)));
    }

    private static DateOnly Last(int year, int month, DayOfWeek day)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var offset = ((int)last.DayOfWeek - (int)day + 7) % 7;
        return last.AddDays(-offset);
    }
}
