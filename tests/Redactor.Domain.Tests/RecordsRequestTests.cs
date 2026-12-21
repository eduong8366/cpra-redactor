using Redactor.Domain;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class RecordsRequestTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateTime Now = new(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc);

    private static readonly BusinessCalendar Calendar = new(
        Enumerable.Range(2026, 2).SelectMany(CaliforniaHolidays.ForYear).Select(h => h.Date));

    private static DeadlineDates DeadlineFor(DateOnly received) =>
        DeadlineCalculator.Calculate(DeadlineRule.Statutory, received, Calendar)!;

    private static RecordsRequest NewRequest(string description = "All emails about the Elm Street repaving project.") =>
        Create(Today.AddDays(-2), description);

    private static RecordsRequest Create(DateOnly received, string description = "Records", DateOnly? today = null) =>
        RecordsRequest.Create("R-2026-00001", description, received, DeadlineFor(received), "user-1", today ?? Today, Now);

    private static IReadOnlyList<string> Edit(RecordsRequest r, string? description = null, DateOnly? received = null, RequestStatus? status = null, DateOnly? today = null) =>
        r.Update(description ?? r.Description, received ?? r.ReceivedDate, status ?? r.Status, DeadlineFor, today ?? Today, Now.AddHours(1));

    [Fact]
    public void Create_trims_the_description_and_starts_open()
    {
        var request = NewRequest("  Budget memos for 2025.  ");

        request.Description.ShouldBe("Budget memos for 2025.");
        request.Status.ShouldBe(RequestStatus.Open);
        request.CreatedAtUtc.ShouldBe(Now);
        request.UpdatedAtUtc.ShouldBe(Now);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_an_empty_description(string description)
    {
        var ex = Should.Throw<DomainValidationException>(() => NewRequest(description));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.Description));
    }

    [Fact]
    public void Create_rejects_an_overlong_description()
    {
        var ex = Should.Throw<DomainValidationException>(
            () => NewRequest(new string('a', RecordsRequest.DescriptionMaxLength + 1)));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.Description));
    }

    [Fact]
    public void Create_accepts_a_description_at_the_maximum_length()
    {
        Should.NotThrow(() => NewRequest(new string('a', RecordsRequest.DescriptionMaxLength)));
    }

    [Fact]
    public void Create_rejects_a_future_received_date()
    {
        var ex = Should.Throw<DomainValidationException>(() => Create(Today.AddDays(1)));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.ReceivedDate));
    }

    [Fact]
    public void Create_accepts_today_as_the_received_date()
    {
        Should.NotThrow(() => Create(Today));
    }

    [Fact]
    public void Create_rejects_an_implausibly_old_received_date()
    {
        var ex = Should.Throw<DomainValidationException>(() => RecordsRequest.Create(
            "R-1", "Records", new DateOnly(1999, 12, 31), DeadlineFor(new DateOnly(2000, 1, 1)), "user-1", Today, Now));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.ReceivedDate));
    }

    [Fact]
    public void Create_reports_every_invalid_field_at_once()
    {
        var ex = Should.Throw<DomainValidationException>(() => Create(Today.AddDays(5), ""));

        ex.Errors.Keys.ShouldBe([nameof(RecordsRequest.Description), nameof(RecordsRequest.ReceivedDate)], ignoreOrder: true);
    }

    [Fact]
    public void Create_stores_the_deadline()
    {
        var request = Create(new DateOnly(2026, 12, 2));

        request.DeadlineRuleId.ShouldBe(1);
        request.DeterminationDueDate.ShouldBe(new DateOnly(2026, 12, 14));
        request.DueDate.ShouldBe(new DateOnly(2026, 12, 14));
        request.IsExtended.ShouldBeFalse();
        request.ExtendedDueDate.ShouldBeNull();
    }

    [Fact]
    public void Update_returns_the_changed_fields_and_touches_the_timestamp()
    {
        var request = NewRequest();

        var changed = Edit(request, "New scope", status: RequestStatus.InProgress);

        changed.ShouldBe([nameof(RecordsRequest.Description), nameof(RecordsRequest.Status)]);
        request.UpdatedAtUtc.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void Update_with_no_changes_leaves_the_timestamp_alone()
    {
        var request = NewRequest();

        var changed = Edit(request);

        changed.ShouldBeEmpty();
        request.UpdatedAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void Update_rejects_an_undefined_status()
    {
        var request = NewRequest();

        var ex = Should.Throw<DomainValidationException>(() => Edit(request, status: (RequestStatus)99));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.Status));
    }

    [Fact]
    public void Update_that_fails_validation_changes_nothing()
    {
        var request = NewRequest();
        var before = request.Description;

        Should.Throw<DomainValidationException>(() => Edit(request, "", status: RequestStatus.Closed));

        request.Description.ShouldBe(before);
        request.Status.ShouldBe(RequestStatus.Open);
    }

    [Fact]
    public void Changing_the_received_date_recalculates_the_deadline()
    {
        var request = Create(new DateOnly(2026, 12, 1));

        var changed = Edit(request, received: new DateOnly(2026, 12, 2));

        changed.ShouldBe([nameof(RecordsRequest.ReceivedDate), nameof(RecordsRequest.DeterminationDueDate)]);
        request.DeterminationDueDate.ShouldBe(new DateOnly(2026, 12, 14));
        request.DueDate.ShouldBe(request.DeterminationDueDate);
    }

    [Fact]
    public void Moving_the_received_date_across_the_rule_change_switches_the_rule()
    {
        var request = Create(new DateOnly(2026, 12, 31), today: new DateOnly(2027, 1, 5));

        var changed = Edit(request, received: new DateOnly(2027, 1, 4), today: new DateOnly(2027, 1, 5));

        changed.ShouldContain(nameof(RecordsRequest.DeadlineRuleId));
        request.DeadlineRuleId.ShouldBe(2);
        request.DeterminationDueDate.ShouldBe(new DateOnly(2027, 1, 19));
    }

    [Fact]
    public void Update_does_not_recalculate_when_the_received_date_is_unchanged()
    {
        var request = NewRequest();

        request.Update(request.Description, request.ReceivedDate, RequestStatus.InProgress,
            _ => throw new InvalidOperationException("Should not be called."), Today, Now);
    }

    [Fact]
    public void Extend_sets_the_extended_deadline_and_reason()
    {
        var request = Create(new DateOnly(2026, 12, 1));

        request.Extend(ExtensionReason.VoluminousRecords, DeadlineFor(request.ReceivedDate), new DateOnly(2026, 12, 10), Now.AddHours(2));

        request.IsExtended.ShouldBeTrue();
        request.ExtendedDueDate.ShouldBe(new DateOnly(2026, 12, 28));
        request.DueDate.ShouldBe(new DateOnly(2026, 12, 28));
        request.DeterminationDueDate.ShouldBe(new DateOnly(2026, 12, 11));
        request.ExtensionReason.ShouldBe(ExtensionReason.VoluminousRecords);
        request.ExtendedOn.ShouldBe(new DateOnly(2026, 12, 10));
        request.UpdatedAtUtc.ShouldBe(Now.AddHours(2));
    }

    [Fact]
    public void Extend_is_allowed_on_the_original_deadline_itself()
    {
        var request = Create(new DateOnly(2026, 12, 1));

        request.ExtensionBlocker(new DateOnly(2026, 12, 11)).ShouldBeNull();
    }

    [Fact]
    public void Extend_after_the_original_deadline_is_rejected()
    {
        var request = Create(new DateOnly(2026, 12, 1));

        var ex = Should.Throw<DomainValidationException>(() =>
            request.Extend(ExtensionReason.Consultation, DeadlineFor(request.ReceivedDate), new DateOnly(2026, 12, 12), Now));

        ex.Errors["Extension"].Single().ShouldContain("December 11, 2026");
        request.IsExtended.ShouldBeFalse();
    }

    [Fact]
    public void Extend_twice_is_rejected()
    {
        var request = Create(new DateOnly(2026, 12, 10));
        request.Extend(ExtensionReason.Consultation, DeadlineFor(request.ReceivedDate), Today, Now);

        var ex = Should.Throw<DomainValidationException>(() =>
            request.Extend(ExtensionReason.FieldFacilities, DeadlineFor(request.ReceivedDate), Today, Now));

        ex.Errors["Extension"].Single().ShouldContain("already been extended");
        request.ExtensionReason.ShouldBe(ExtensionReason.Consultation);
    }

    [Fact]
    public void Extend_of_a_closed_request_is_rejected()
    {
        var request = Create(new DateOnly(2026, 12, 10));
        Edit(request, status: RequestStatus.Closed);

        request.ExtensionBlocker(Today).ShouldNotBeNull();
        Should.Throw<DomainValidationException>(() =>
            request.Extend(ExtensionReason.Consultation, DeadlineFor(request.ReceivedDate), Today, Now));
    }

    [Fact]
    public void Extend_rejects_an_undefined_reason()
    {
        var request = Create(new DateOnly(2026, 12, 10));

        var ex = Should.Throw<DomainValidationException>(() =>
            request.Extend((ExtensionReason)42, DeadlineFor(request.ReceivedDate), Today, Now));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.ExtensionReason));
    }

    [Fact]
    public void Changing_the_received_date_of_an_extended_request_recalculates_both_deadlines()
    {
        var request = Create(new DateOnly(2026, 12, 1));
        request.Extend(ExtensionReason.Consultation, DeadlineFor(request.ReceivedDate), new DateOnly(2026, 12, 10), Now);

        var changed = Edit(request, received: new DateOnly(2026, 12, 5));

        changed.ShouldContain(nameof(RecordsRequest.ExtendedDueDate));
        request.DeterminationDueDate.ShouldBe(new DateOnly(2026, 12, 15));
        request.ExtendedDueDate.ShouldBe(new DateOnly(2026, 12, 29));
        request.DueDate.ShouldBe(new DateOnly(2026, 12, 29));
    }

    [Theory]
    [InlineData("2026-12-14", 0)]
    [InlineData("2026-12-10", 4)]
    [InlineData("2026-12-20", -6)]
    public void Days_remaining_counts_calendar_days_to_the_deadline(string today, int expected)
    {
        var request = Create(new DateOnly(2026, 12, 2));

        request.DaysRemaining(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(expected);
    }
}
