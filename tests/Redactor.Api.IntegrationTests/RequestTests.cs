using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Infrastructure.Identity;

namespace Redactor.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class RequestTests(ApiFactory factory)
{
    private static object NewRequest(string description = "All emails about the Elm Street repaving project.") =>
        new { description, receivedDate = "2026-12-01" };

    private static async Task<RequestResponse> CreateAsync(TestApiClient client, string? description = null)
    {
        var response = await client.PostAsync("/api/v1/requests", NewRequest(description ?? $"Records {Guid.NewGuid():N}"));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
    }

    private static async Task<List<AuditEventResponse>> AuditForAsync(ApiFactory factory, int requestId)
    {
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var page = await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?requestId={requestId}");
        return page.Items.ToList();
    }

    [Fact]
    public async Task Create_returns_201_with_a_location_and_a_generated_number()
    {
        using var client = await factory.CreateStaffClientAsync();

        var response = await client.PostAsync("/api/v1/requests", NewRequest("  Budget memos for 2025.  "));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
        response.Headers.Location!.AbsolutePath.ShouldBe($"/api/v1/requests/{created.Id}");
        created.RequestNumber.ShouldMatch(@"^R-\d{4}-\d{5}$");
        created.Description.ShouldBe("Budget memos for 2025.");
        created.Status.ShouldBe("Open");
        created.CreatedByUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        created.RowVersion.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Request_numbers_are_unique()
    {
        using var client = await factory.CreateStaffClientAsync();

        var a = await CreateAsync(client);
        var b = await CreateAsync(client);

        a.RequestNumber.ShouldNotBe(b.RequestNumber);
    }

    [Fact]
    public async Task Create_writes_an_audit_event_without_the_description()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client, "Records mentioning 4417 Juniper Lane.");

        var events = await AuditForAsync(factory, created.Id);

        var e = events.ShouldHaveSingleItem();
        e.Action.ShouldBe("request.create");
        e.EntityType.ShouldBe("RecordsRequest");
        e.EntityId.ShouldBe(created.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        e.ActorUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        e.ActorRole.ShouldBe("Staff");
        e.DetailsJson.ShouldNotContain("Juniper");
    }

    [Fact]
    public async Task Invalid_input_returns_field_errors_and_writes_no_audit_event()
    {
        using var client = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var before = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=1")).Total;

        var response = await client.PostAsync("/api/v1/requests", new { description = "", receivedDate = "2999-01-01" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = problem.GetProperty("errors");
        errors.TryGetProperty("description", out _).ShouldBeTrue();
        errors.TryGetProperty("receivedDate", out _).ShouldBeTrue();

        // Only the supervisor's own login was added.
        var after = await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=1");
        after.Total.ShouldBe(before);
    }

    [Fact]
    public async Task Get_returns_the_request_and_404_for_an_unknown_id()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);

        (await client.GetJsonAsync<RequestResponse>($"/api/v1/requests/{created.Id}")).ShouldBe(created);
        (await client.GetAsync("/api/v1/requests/999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_changes_the_request_and_audits_the_changed_fields()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);

        var response = await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = "Narrowed: emails from March only.",
            receivedDate = created.ReceivedDate,
            status = "InProgress",
            rowVersion = created.RowVersion,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var updated = (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!;
        updated.Status.ShouldBe("InProgress");
        updated.RowVersion.ShouldNotBe(created.RowVersion);

        var audit = (await AuditForAsync(factory, created.Id)).First();
        audit.Action.ShouldBe("request.update");
        using var details = JsonDocument.Parse(audit.DetailsJson);
        details.RootElement.GetProperty("fields").EnumerateArray().Select(f => f.GetString())
            .ShouldBe(["Description", "Status"]);
        details.RootElement.GetProperty("statusFrom").GetString().ShouldBe("Open");
        details.RootElement.GetProperty("statusTo").GetString().ShouldBe("InProgress");
        audit.DetailsJson.ShouldNotContain("March");
    }

    [Fact]
    public async Task Update_with_a_stale_row_version_returns_409()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);
        object Edit(string description) => new { description, receivedDate = created.ReceivedDate, status = "Open", rowVersion = created.RowVersion };

        (await client.PutAsync($"/api/v1/requests/{created.Id}", Edit("First edit"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = await client.PutAsync($"/api/v1/requests/{created.Id}", Edit("Second edit"));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await client.GetJsonAsync<RequestResponse>($"/api/v1/requests/{created.Id}")).Description.ShouldBe("First edit");
    }

    [Fact]
    public async Task Update_without_changes_does_not_write_an_audit_event()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);

        var response = await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = created.Description,
            receivedDate = created.ReceivedDate,
            status = created.Status,
            rowVersion = created.RowVersion,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AuditForAsync(factory, created.Id)).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-base64!")]
    [InlineData("AAAA")]
    public async Task Update_with_a_malformed_row_version_returns_400(string rowVersion)
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);

        var response = await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = "x",
            receivedDate = created.ReceivedDate,
            status = "Open",
            rowVersion,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_of_an_unknown_request_returns_404()
    {
        using var client = await factory.CreateStaffClientAsync();

        var response = await client.PutAsync("/api/v1/requests/999999", new
        {
            description = "x",
            receivedDate = "2026-12-01",
            status = "Open",
            rowVersion = "AAAAAAAAB9E=",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_filters_by_status()
    {
        using var client = await factory.CreateStaffClientAsync();
        var created = await CreateAsync(client);
        (await client.PutAsync($"/api/v1/requests/{created.Id}", new
        {
            description = created.Description,
            receivedDate = created.ReceivedDate,
            status = "Closed",
            rowVersion = created.RowVersion,
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var closed = await client.GetJsonAsync<PagedResponse<RequestResponse>>("/api/v1/requests?status=Closed&pageSize=100");

        closed.Items.ShouldContain(r => r.Id == created.Id);
        closed.Items.ShouldAllBe(r => r.Status == "Closed");
    }

    [Fact]
    public async Task List_rejects_an_unknown_status_with_400()
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.GetAsync("/api/v1/requests?status=Bogus")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task List_caps_the_page_size()
    {
        using var client = await factory.CreateStaffClientAsync();

        var page = await client.GetJsonAsync<PagedResponse<RequestResponse>>("/api/v1/requests?pageSize=5000");

        page.PageSize.ShouldBe(100);
    }
}
