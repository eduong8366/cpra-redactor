using Redactor.Domain;
using Redactor.Domain.Requests;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class RecordsRequestTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateTime Now = new(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc);

    private static RecordsRequest NewRequest(string description = "All emails about the Elm Street repaving project.") =>
        RecordsRequest.Create("R-2026-00001", description, Today.AddDays(-2), "user-1", Today, Now);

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
        var ex = Should.Throw<DomainValidationException>(
            () => RecordsRequest.Create("R-1", "Records", Today.AddDays(1), "user-1", Today, Now));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.ReceivedDate));
    }

    [Fact]
    public void Create_accepts_today_as_the_received_date()
    {
        Should.NotThrow(() => RecordsRequest.Create("R-1", "Records", Today, "user-1", Today, Now));
    }

    [Fact]
    public void Create_rejects_an_implausibly_old_received_date()
    {
        var ex = Should.Throw<DomainValidationException>(
            () => RecordsRequest.Create("R-1", "Records", new DateOnly(1999, 12, 31), "user-1", Today, Now));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.ReceivedDate));
    }

    [Fact]
    public void Create_reports_every_invalid_field_at_once()
    {
        var ex = Should.Throw<DomainValidationException>(
            () => RecordsRequest.Create("R-1", "", Today.AddDays(5), "user-1", Today, Now));

        ex.Errors.Keys.ShouldBe([nameof(RecordsRequest.Description), nameof(RecordsRequest.ReceivedDate)], ignoreOrder: true);
    }

    [Fact]
    public void Update_returns_the_changed_fields_and_touches_the_timestamp()
    {
        var request = NewRequest();
        var later = Now.AddHours(1);

        var changed = request.Update("New scope", request.ReceivedDate, RequestStatus.InProgress, Today, later);

        changed.ShouldBe([nameof(RecordsRequest.Description), nameof(RecordsRequest.Status)]);
        request.UpdatedAtUtc.ShouldBe(later);
    }

    [Fact]
    public void Update_with_no_changes_leaves_the_timestamp_alone()
    {
        var request = NewRequest();

        var changed = request.Update(request.Description, request.ReceivedDate, request.Status, Today, Now.AddHours(1));

        changed.ShouldBeEmpty();
        request.UpdatedAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void Update_rejects_an_undefined_status()
    {
        var request = NewRequest();

        var ex = Should.Throw<DomainValidationException>(
            () => request.Update(request.Description, request.ReceivedDate, (RequestStatus)99, Today, Now));

        ex.Errors.ShouldContainKey(nameof(RecordsRequest.Status));
    }

    [Fact]
    public void Update_that_fails_validation_changes_nothing()
    {
        var request = NewRequest();
        var before = request.Description;

        Should.Throw<DomainValidationException>(
            () => request.Update("", request.ReceivedDate, RequestStatus.Closed, Today, Now));

        request.Description.ShouldBe(before);
        request.Status.ShouldBe(RequestStatus.Open);
    }
}
