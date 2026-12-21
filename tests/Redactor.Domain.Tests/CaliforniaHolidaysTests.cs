using Redactor.Domain.Deadlines;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class CaliforniaHolidaysTests
{
    private static DateOnly D(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Lists_the_twelve_state_office_closures_for_2026()
    {
        var dates = CaliforniaHolidays.ForYear(2026).Select(h => h.Date).ToList();

        dates.ShouldBe(
        [
            D("2026-01-01"), D("2026-01-19"), D("2026-02-12"), D("2026-02-16"), D("2026-03-31"), D("2026-05-25"),
            D("2026-07-04"), D("2026-09-07"), D("2026-11-11"), D("2026-11-26"), D("2026-11-27"), D("2026-12-25"),
        ]);
    }

    [Fact]
    public void A_holiday_on_a_Sunday_is_observed_on_the_Monday()
    {
        var holidays = CaliforniaHolidays.ForYear(2027);

        holidays.ShouldContain(new HolidayDefinition(D("2027-07-05"), "Independence Day (observed)"));
        holidays.ShouldNotContain(h => h.Date == D("2027-07-04"));
        CaliforniaHolidays.ForYear(2022).ShouldContain(h => h.Date == D("2022-12-26"));
    }

    [Fact]
    public void A_holiday_on_a_Saturday_is_not_moved()
    {
        var holidays = CaliforniaHolidays.ForYear(2027);

        holidays.ShouldContain(h => h.Date == D("2027-12-25"));
        holidays.ShouldNotContain(h => h.Date == D("2027-12-24") || h.Date == D("2027-12-27"));
    }

    [Fact]
    public void A_Sunday_New_Years_Day_is_observed_in_the_same_year()
    {
        CaliforniaHolidays.ForYear(2023).ShouldContain(new HolidayDefinition(D("2023-01-02"), "New Year's Day (observed)"));
    }

    [Fact]
    public void Every_year_has_twelve_distinct_dates_in_that_year()
    {
        for (var year = 2000; year <= 2040; year++)
        {
            var dates = CaliforniaHolidays.ForYear(year).Select(h => h.Date).ToList();

            dates.Count.ShouldBe(12);
            dates.Distinct().Count().ShouldBe(12, $"year {year}");
            dates.ShouldAllBe(d => d.Year == year);
        }
    }
}
