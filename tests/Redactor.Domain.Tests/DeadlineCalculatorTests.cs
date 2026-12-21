using Redactor.Domain.Deadlines;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class DeadlineCalculatorTests
{
    private static readonly BusinessCalendar California = new(
        Enumerable.Range(2025, 4).SelectMany(CaliforniaHolidays.ForYear).Select(h => h.Date));

    private static readonly DeadlineRule CalendarRule = DeadlineRule.Statutory.Single(r => r.Code == DeadlineRule.CalendarDaysCode);
    private static readonly DeadlineRule BusinessRule = DeadlineRule.Statutory.Single(r => r.Code == DeadlineRule.BusinessDaysCode);

    private static DateOnly D(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    public static TheoryData<string, string, string, string> CalendarCases => new()
    {
        // received, determination due, due if extended, why
        { "2026-12-01", "2026-12-11", "2026-12-28", "weekday to weekday; the extension lands on Christmas" },
        { "2026-12-02", "2026-12-14", "2026-12-28", "Saturday rolls to Monday" },
        { "2026-12-05", "2026-12-15", "2026-12-29", "received on a Saturday: still day 0" },
        { "2026-12-15", "2026-12-28", "2027-01-08", "Christmas Friday, then the weekend" },
        { "2026-11-16", "2026-11-30", "2026-12-10", "Thanksgiving and the day after, then the weekend" },
        { "2026-12-22", "2027-01-04", "2027-01-15", "across the year: New Year's Day Friday" },
        { "2026-12-31", "2027-01-11", "2027-01-25", "received before AB 1821: calendar days into 2027" },
    };

    [Theory]
    [MemberData(nameof(CalendarCases))]
    public void Calendar_rule_counts_days_and_rolls_forward(string received, string due, string extended, string why)
    {
        var dates = DeadlineCalculator.Calculate(CalendarRule, D(received), California);

        dates.DeterminationDue.ShouldBe(D(due), why);
        dates.DueIfExtended.ShouldBe(D(extended), why);
        dates.RuleId.ShouldBe(CalendarRule.Id);
    }

    public static TheoryData<string, string, string, string> BusinessCases => new()
    {
        { "2027-01-04", "2027-01-19", "2027-02-08", "skips Martin Luther King Jr. Day" },
        { "2027-01-15", "2027-02-01", "2027-02-23", "MLK Day; the extension skips Lincoln Day and Presidents' Day" },
        { "2027-01-01", "2027-01-15", "2027-02-05", "received on a holiday: counting starts the next business day" },
        { "2027-01-02", "2027-01-15", "2027-02-05", "received on a Saturday" },
        { "2027-11-22", "2027-12-08", "2027-12-28", "Thanksgiving and the day after" },
        { "2027-12-24", "2028-01-07", "2028-01-28", "across the year: Christmas and New Year's Day on Saturdays are not moved" },
    };

    [Theory]
    [MemberData(nameof(BusinessCases))]
    public void Business_rule_counts_only_business_days(string received, string due, string extended, string why)
    {
        var dates = DeadlineCalculator.Calculate(BusinessRule, D(received), California);

        dates.DeterminationDue.ShouldBe(D(due), why);
        dates.DueIfExtended.ShouldBe(D(extended), why);
    }

    [Theory]
    [InlineData("2026-12-31", DeadlineRule.CalendarDaysCode, "2027-01-11")]
    [InlineData("2027-01-01", DeadlineRule.BusinessDaysCode, "2027-01-15")]
    [InlineData("2000-01-01", DeadlineRule.CalendarDaysCode, "2000-01-11")]
    public void The_rule_in_force_on_the_received_date_applies(string received, string code, string due)
    {
        var dates = DeadlineCalculator.Calculate(DeadlineRule.Statutory, D(received), California)!;

        dates.RuleId.ShouldBe(DeadlineRule.Statutory.Single(r => r.Code == code).Id);
        dates.DeterminationDue.ShouldBe(D(due));
    }

    [Fact]
    public void No_rule_applies_before_the_first_one_starts()
    {
        DeadlineCalculator.SelectRule(DeadlineRule.Statutory, new DateOnly(1999, 12, 31)).ShouldBeNull();
        DeadlineCalculator.Calculate(DeadlineRule.Statutory, new DateOnly(1999, 12, 31), California).ShouldBeNull();
    }

    [Fact]
    public void Rule_order_in_the_list_does_not_matter()
    {
        var reversed = DeadlineRule.Statutory.Reverse().ToList();

        DeadlineCalculator.SelectRule(reversed, D("2027-06-01"))!.Code.ShouldBe(DeadlineRule.BusinessDaysCode);
        DeadlineCalculator.SelectRule(reversed, D("2026-06-01"))!.Code.ShouldBe(DeadlineRule.CalendarDaysCode);
    }

    [Fact]
    public void Calculating_with_a_rule_that_had_not_started_is_an_error()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => DeadlineCalculator.Calculate(BusinessRule, D("2026-12-31"), California));
    }

    [Fact]
    public void Without_holidays_only_weekends_are_skipped()
    {
        DeadlineCalculator.Calculate(CalendarRule, D("2026-12-15"), BusinessCalendar.WeekendsOnly)
            .DeterminationDue.ShouldBe(D("2026-12-25"));
    }

    [Fact]
    public void A_calendar_rule_without_roll_forward_can_end_on_a_weekend()
    {
        var rule = new DeadlineRule(9, "TEST", D("2000-01-01"), 10, 14, DayType.Calendar, rollForwardToBusinessDay: false, "Test", null);

        DeadlineCalculator.Calculate(rule, D("2026-12-02"), California).DeterminationDue.ShouldBe(D("2026-12-12"));
    }

    [Fact]
    public void A_rule_without_an_extension_period_gives_the_same_date_twice()
    {
        var rule = new DeadlineRule(9, "TEST", D("2000-01-01"), 5, 0, DayType.Business, true, "Test", null);

        var dates = DeadlineCalculator.Calculate(rule, D("2027-01-15"), California);

        dates.DueIfExtended.ShouldBe(dates.DeterminationDue);
    }

    [Fact]
    public void Agency_closures_added_to_the_calendar_are_skipped()
    {
        var withFurlough = new BusinessCalendar(
            CaliforniaHolidays.ForYear(2027).Select(h => h.Date).Append(D("2027-01-19")));

        DeadlineCalculator.Calculate(BusinessRule, D("2027-01-04"), withFurlough).DeterminationDue.ShouldBe(D("2027-01-20"));
    }

    [Fact]
    public void A_calendar_with_every_day_closed_fails_instead_of_looping()
    {
        var start = D("2027-01-01");
        var everyDay = new BusinessCalendar(Enumerable.Range(0, 4000).Select(start.AddDays));

        Should.Throw<InvalidOperationException>(() => everyDay.OnOrNextBusinessDay(start));
    }

    [Fact]
    public void Business_days_exclude_weekends_and_holidays()
    {
        California.IsBusinessDay(D("2027-01-15")).ShouldBeTrue();
        California.IsBusinessDay(D("2027-01-16")).ShouldBeFalse();
        California.IsBusinessDay(D("2027-01-17")).ShouldBeFalse();
        California.IsBusinessDay(D("2027-01-18")).ShouldBeFalse();
        California.IsHoliday(D("2027-01-18")).ShouldBeTrue();
    }
}
