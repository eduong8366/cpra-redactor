using System.Net;
using Redactor.Api.IntegrationTests.Infrastructure;

namespace Redactor.Api.IntegrationTests;

/// <summary>Who can call what. Grows as endpoints are added (extensions, holiday changes, approval, return and export are Supervisor-only).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AuthorizationTests(ApiFactory factory)
{
    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "GET", "/api/v1/requests" },
        { "GET", "/api/v1/requests/1" },
        { "POST", "/api/v1/requests" },
        { "PUT", "/api/v1/requests/1" },
        { "GET", "/api/v1/requests/1/deadline-preview" },
        { "POST", "/api/v1/requests/1/extension" },
        { "GET", "/api/v1/deadlines/preview?receivedDate=2027-01-15" },
        { "GET", "/api/v1/deadlines/rules" },
        { "GET", "/api/v1/deadlines/holidays?year=2027" },
        { "POST", "/api/v1/deadlines/holidays" },
        { "DELETE", "/api/v1/deadlines/holidays/2027-01-18" },
        { "GET", "/api/v1/audit" },
        { "GET", "/api/v1/audit/verify-chain" },
        { "GET", "/api/v1/documents/1/suggestions" },
        { "GET", "/api/v1/documents/1/workflow" },
        { "POST", "/api/v1/documents/1/submit" },
        { "POST", "/api/v1/documents/1/approve" },
        { "POST", "/api/v1/documents/1/return" },
        { "POST", "/api/v1/documents/1/exports" },
        { "GET", "/api/v1/exports/1" },
        { "GET", "/api/v1/exports/1/file" },
        { "POST", "/api/v1/auth/logout" },
    };

    public static TheoryData<string> SupervisorOnlyEndpoints => new()
    {
        "/api/v1/audit",
        "/api/v1/audit/verify-chain",
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task Anonymous_callers_get_401(string method, string path)
    {
        using var client = factory.CreateApiClient();
        await client.EnsureAntiforgeryAsync();

        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (method is "POST" or "PUT")
        {
            request.Content = System.Net.Http.Json.JsonContent.Create(new { });
        }

        var response = await client.Http.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(SupervisorOnlyEndpoints))]
    public async Task Staff_get_403_from_supervisor_endpoints(string path)
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(SupervisorOnlyEndpoints))]
    public async Task Supervisors_can_call_supervisor_endpoints(string path)
    {
        using var client = await factory.CreateSupervisorClientAsync();

        (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/v1/documents/1/approve")]
    [InlineData("/api/v1/documents/1/return")]
    [InlineData("/api/v1/documents/1/exports")]
    public async Task Staff_cannot_approve_return_or_export(string path)
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.PostAsync(path, new { comment = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Supervisors_can_also_work_on_requests()
    {
        using var client = await factory.CreateSupervisorClientAsync();

        var response = await client.PostAsync("/api/v1/requests", new { description = "Fleet maintenance logs.", receivedDate = "2026-12-01" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Mutating_request_without_antiforgery_header_is_rejected_even_when_signed_in()
    {
        using var client = await factory.CreateStaffClientAsync();
        client.SendXsrfHeader = false;

        var response = await client.PostAsync("/api/v1/requests", new { description = "Anything.", receivedDate = "2026-12-01" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
