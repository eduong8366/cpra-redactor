using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Redactor.Api.IntegrationTests.Infrastructure;

namespace Redactor.Api.IntegrationTests;

/// <summary>Deadlines as the API computes them. The agency date is fixed at <see cref="ApiFactory.Today"/> (Wed 2027-01-20).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DeadlineTests(ApiFactory factory)
{
    private static DateOnly D(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<RequestResponse> CreateAsync(TestApiClient client, string receivedDate)
    {
        var response = await client.PostAsync("/api/v1/requests", new { description = $"Records {Guid.NewGuid():N}", receivedDate });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
    }

    private static Task<HttpResponseMessage> ExtendAsync(TestApiClient client, RequestResponse request, string reason = "VoluminousRecords") =>
        client.PostAsync($"/api/v1/requests/{request.Id}/extension", new { reason, rowVersion = request.RowVersion });

    [Fact]
    public async Task A_request_received_in_2026_uses_calendar_days()
    {
        using var client = await factory.CreateStaffClientAsync();

        var created = await CreateAsync(client, "2026-12-15");

        created.Deadline.RuleCode.ShouldBe("CPRA-CALENDAR");
        created.Deadline.DayType.ShouldBe("Calendar");
        created.Deadline.Citation.ShouldContain("7922.535");
        created.Deadline.DeterminationDueDate.ShouldBe(D("2026-12-28"));
        created.Deadline.DueDate.ShouldBe(D("2026-12-28"));
        created.Deadline.ExtendedDueDate.ShouldBeNull();
        created.Deadline.DaysRemaining.ShouldBe(-23);
    }

    [Fact]
    public async Task A_request_received_in_2027_uses_business_days_and_skips_the_holiday()
    {
        using var client = await factory.CreateStaffClientAsync();

        var created = await CreateAsync(client, "2027-01-15");

        created.Deadline.RuleCode.ShouldBe("CPRA-AB1821");
        created.Deadline.DayType.ShouldBe("Business");
        created.Deadline.DeterminationDueDate.ShouldBe(D("2027-02-01"));
        created.Deadline.DaysRemaining.ShouldBe(12);
    }

    [Fact]
    public async Task Creating_a_request_audits_its_deadline()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client, "2027-01-15");

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var audit = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?requestId={created.Id}")).Items.Single();

        using var details = JsonDocument.Parse(audit.DetailsJson);
        details.RootElement.GetProperty("determinationDueDate").GetString().ShouldBe("2027-02-01");
        details.RootElement.GetProperty("deadlineRuleId").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Changing_the_received_date_recalculates_the_deadline()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client, "2027-01-15");

        var response = await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = created.Description,
            receivedDate = "2026-12-31",
            status = "Open",
            rowVersion = created.RowVersion,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var updated = (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
        updated.Deadline.RuleCode.ShouldBe("CPRA-CALENDAR");
        updated.Deadline.DeterminationDueDate.ShouldBe(D("2027-01-11"));
    }

    [Fact]
    public async Task Preview_explains_the_calculation_and_the_holidays_it_skips()
    {
        using var client = await factory.CreateStaffClientAsync();

        var preview = await client.GetJsonAsync<PreviewResponse>("/api/v1/deadlines/preview?receivedDate=2027-01-15");

        preview.Rule.Code.ShouldBe("CPRA-AB1821");
        preview.Rule.InitialDays.ShouldBe(10);
        preview.Rule.ExtensionDays.ShouldBe(14);
        preview.DeterminationDueDate.ShouldBe(D("2027-02-01"));
        preview.DueIfExtended.ShouldBe(D("2027-02-23"));
        preview.HolidaysSkipped.Select(h => h.Date).ShouldBe([D("2027-01-18"), D("2027-02-12"), D("2027-02-15")]);
    }

    [Theory]
    [InlineData("1999-12-31")]
    [InlineData("not-a-date")]
    public async Task Preview_rejects_an_invalid_received_date(string receivedDate)
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.GetAsync($"/api/v1/deadlines/preview?receivedDate={receivedDate}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rules_lists_both_rules_in_order()
    {
        using var client = await factory.CreateStaffClientAsync();

        var rules = await client.GetJsonAsync<List<RuleResponse>>("/api/v1/deadlines/rules");

        rules.Select(r => r.Code).ShouldBe(["CPRA-CALENDAR", "CPRA-AB1821"]);
        rules[1].EffectiveFrom.ShouldBe(D("2027-01-01"));
    }

    [Fact]
    public async Task Default_holidays_are_seeded_with_Sunday_holidays_observed_on_Monday()
    {
        using var client = await factory.CreateStaffClientAsync();

        var holidays = await client.GetJsonAsync<List<HolidayResponse>>("/api/v1/deadlines/holidays?year=2027");

        holidays.Count.ShouldBe(12);
        holidays.ShouldContain(new HolidayResponse(D("2027-07-05"), "Independence Day (observed)"));
    }

    [Fact]
    public async Task Request_preview_says_whether_an_extension_is_possible()
    {
        using var client = await factory.CreateStaffClientAsync();
        var open = await CreateAsync(client, "2027-01-15");
        var late = await CreateAsync(client, "2026-12-01");

        var canExtend = await client.GetJsonAsync<RequestPreviewResponse>($"/api/v1/requests/{open.Id}/deadline-preview");
        var tooLate = await client.GetJsonAsync<RequestPreviewResponse>($"/api/v1/requests/{late.Id}/deadline-preview");

        canExtend.CanExtend.ShouldBeTrue();
        canExtend.CannotExtendReason.ShouldBeNull();
        canExtend.Calculation.DueIfExtended.ShouldBe(D("2027-02-23"));
        tooLate.CanExtend.ShouldBeFalse();
        tooLate.CannotExtendReason!.ShouldContain("December 11, 2026");
        (await client.GetAsync("/api/v1/requests/999999/deadline-preview")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_cannot_grant_an_extension()
    {
        using var staff = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(staff, "2027-01-15");

        (await ExtendAsync(staff, created)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_supervisor_extends_the_deadline_once_and_it_is_audited()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var created = await CreateAsync(staff, "2027-01-15");

        var response = await ExtendAsync(supervisor, created);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var extended = (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
        extended.Deadline.DeterminationDueDate.ShouldBe(D("2027-02-01"));
        extended.Deadline.ExtendedDueDate.ShouldBe(D("2027-02-23"));
        extended.Deadline.DueDate.ShouldBe(D("2027-02-23"));
        extended.Deadline.ExtensionReason.ShouldBe("VoluminousRecords");
        extended.Deadline.ExtendedOn.ShouldBe(ApiFactory.Today);
        extended.Deadline.DaysRemaining.ShouldBe(34);

        var audit = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?requestId={created.Id}")).Items[0];
        audit.Action.ShouldBe("request.extend");
        audit.ActorRole.ShouldBe("Supervisor");
        using var details = JsonDocument.Parse(audit.DetailsJson);
        details.RootElement.GetProperty("reason").GetString().ShouldBe("VoluminousRecords");
        details.RootElement.GetProperty("extendedDueDate").GetString().ShouldBe("2027-02-23");

        var again = await ExtendAsync(supervisor, extended, "Consultation");
        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await again.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("errors").GetProperty("extension")[0].GetString()!.ShouldContain("already been extended");
    }

    [Fact]
    public async Task An_extension_after_the_original_deadline_is_rejected()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var created = await CreateAsync(staff, "2026-12-01");

        var response = await ExtendAsync(supervisor, created);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await staff.GetJsonAsync<RequestResponse>($"/api/v1/requests/{created.Id}")).Deadline.ExtendedDueDate.ShouldBeNull();
    }

    [Fact]
    public async Task An_extension_with_a_stale_row_version_returns_409()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var created = await CreateAsync(staff, "2027-01-15");
        (await staff.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = "Edited meanwhile",
            receivedDate = created.ReceivedDate,
            status = "InProgress",
            rowVersion = created.RowVersion,
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ExtendAsync(supervisor, created)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("NotAReason")]
    [InlineData("")]
    public async Task An_extension_needs_a_known_reason(string reason)
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var created = await CreateAsync(staff, "2027-01-15");

        (await ExtendAsync(supervisor, created, reason)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deadline_filters_find_requests_due_soon_and_overdue()
    {
        using var client = await factory.CreateStaffClientAsync();
        var dueTomorrow = await CreateAsync(client, "2027-01-06"); // due Thu 2027-01-21
        var dueLater = await CreateAsync(client, "2027-01-15");    // due Mon 2027-02-01
        var overdue = await CreateAsync(client, "2026-12-01");     // due Fri 2026-12-11
        var closed = await CreateAsync(client, "2027-01-06");
        (await client.PutAsync($"/api/v1/requests/{closed.Id}", new
        {
            description = closed.Description,
            receivedDate = closed.ReceivedDate,
            status = "Closed",
            rowVersion = closed.RowVersion,
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var soon = await client.GetJsonAsync<PagedResponse<RequestResponse>>("/api/v1/requests?deadline=DueSoon&pageSize=100");
        var late = await client.GetJsonAsync<PagedResponse<RequestResponse>>("/api/v1/requests?deadline=Overdue&pageSize=100");

        dueTomorrow.Deadline.DeterminationDueDate.ShouldBe(D("2027-01-21"));
        soon.Items.ShouldContain(r => r.Id == dueTomorrow.Id);
        soon.Items.ShouldNotContain(r => r.Id == dueLater.Id || r.Id == overdue.Id || r.Id == closed.Id);
        soon.Items.ShouldAllBe(r => r.Deadline.DaysRemaining >= 0 && r.Deadline.DaysRemaining <= 3);

        late.Items.ShouldContain(r => r.Id == overdue.Id);
        late.Items.ShouldNotContain(r => r.Id == dueTomorrow.Id || r.Id == closed.Id);
        late.Items.ShouldAllBe(r => r.Deadline.DaysRemaining < 0);
        late.Items.Select(r => r.Deadline.DueDate).ShouldBeInOrder(SortDirection.Ascending);
    }

    [Fact]
    public async Task Closed_requests_have_no_days_remaining()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client, "2027-01-15");

        var response = await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = created.Description,
            receivedDate = created.ReceivedDate,
            status = "Closed",
            rowVersion = created.RowVersion,
        });

        (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!.Deadline.DaysRemaining.ShouldBeNull();
    }

    [Fact]
    public async Task List_rejects_an_unknown_deadline_filter()
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.GetAsync("/api/v1/requests?deadline=Someday")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_supervisor_adds_and_removes_an_agency_closure_and_both_are_audited()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        // A date far from the other tests' periods: received Mon 2031-06-02 is due Mon 2031-06-16 without it.
        const string closure = "2031-06-13";

        (await staff.PostAsync("/api/v1/deadlines/holidays", new { date = closure, name = "Furlough" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await supervisor.PostAsync("/api/v1/deadlines/holidays", new { date = closure, name = " " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var added = await supervisor.PostAsync("/api/v1/deadlines/holidays", new { date = closure, name = "Agency furlough day" });
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        (await supervisor.PostAsync("/api/v1/deadlines/holidays", new { date = closure, name = "Again" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var withClosure = await staff.GetJsonAsync<PreviewResponse>("/api/v1/deadlines/preview?receivedDate=2031-06-02");
        withClosure.DeterminationDueDate.ShouldBe(D("2031-06-17"));
        withClosure.HolidaysSkipped.ShouldContain(new HolidayResponse(D(closure), "Agency furlough day"));

        var staffDelete = await staff.Http.DeleteAsync(new Uri($"/api/v1/deadlines/holidays/{closure}", UriKind.Relative));
        staffDelete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await supervisor.Http.DeleteAsync(new Uri($"/api/v1/deadlines/holidays/{closure}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await supervisor.Http.DeleteAsync(new Uri($"/api/v1/deadlines/holidays/{closure}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await staff.GetJsonAsync<PreviewResponse>("/api/v1/deadlines/preview?receivedDate=2031-06-02")).DeterminationDueDate.ShouldBe(D("2031-06-16"));

        var audit = await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=20");
        audit.Items.ShouldContain(e => e.Action == "holiday.add" && e.EntityId == closure);
        audit.Items.ShouldContain(e => e.Action == "holiday.remove" && e.EntityId == closure);
    }
}
