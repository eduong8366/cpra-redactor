using System.Net;
using System.Net.Http.Json;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Infrastructure.Identity;

namespace Redactor.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class AuthTests(ApiFactory factory)
{
    [Fact]
    public async Task Me_reports_anonymous_before_sign_in()
    {
        using var client = factory.CreateApiClient();

        var me = await client.GetJsonAsync<MeResponse>("/api/v1/auth/me");

        me.IsAuthenticated.ShouldBeFalse();
        me.Roles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Antiforgery_endpoint_sets_a_readable_token_cookie()
    {
        using var client = factory.CreateApiClient();

        var response = await client.GetAsync("/api/v1/auth/antiforgery");

        var cookies = response.Headers.GetValues("Set-Cookie").ToList();
        var xsrf = cookies.Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        xsrf.ShouldNotContain("httponly", Case.Insensitive);
        xsrf.ShouldContain("samesite=strict", Case.Insensitive);
    }

    [Fact]
    public async Task Staff_can_sign_in_and_gets_an_http_only_session_cookie()
    {
        using var client = factory.CreateApiClient();

        var response = await client.PostLoginAsync(DemoUsersOptions.StaffUserName, ApiFactory.StaffPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>(TestApiClient.Json))!;
        me.IsAuthenticated.ShouldBeTrue();
        me.UserName.ShouldBe(DemoUsersOptions.StaffUserName);
        me.Roles.ShouldBe(["Staff"]);

        var session = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(".Redactor.Auth=", StringComparison.Ordinal));
        session.ShouldContain("httponly", Case.Insensitive);
        session.ShouldContain("samesite=strict", Case.Insensitive);

        (await client.GetJsonAsync<MeResponse>("/api/v1/auth/me")).IsAuthenticated.ShouldBeTrue();
    }

    [Fact]
    public async Task Login_without_the_antiforgery_header_is_rejected()
    {
        using var client = factory.CreateApiClient();
        await client.EnsureAntiforgeryAsync();
        client.SendXsrfHeader = false;

        var response = await client.PostAsync("/api/v1/auth/login", new { email = DemoUsersOptions.StaffUserName, password = ApiFactory.StaffPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("antiforgery");
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_response()
    {
        using var client = factory.CreateApiClient();
        var (email, _) = await factory.CreateUserAsync();

        var wrongPassword = await client.PostLoginAsync(email, "not-the-password");
        var unknownUser = await client.PostLoginAsync($"nobody-{Guid.NewGuid():N}@demo.test", "whatever-password");

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var a = await wrongPassword.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        var b = await unknownUser.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        a!["detail"].ToString().ShouldBe(b!["detail"].ToString());
    }

    [Fact]
    public async Task Missing_credentials_return_field_errors()
    {
        using var client = factory.CreateApiClient();

        var response = await client.PostLoginAsync("", "");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("\"email\"");
        body.ShouldContain("\"password\"");
    }

    [Fact]
    public async Task Account_locks_after_five_failed_attempts()
    {
        using var client = factory.CreateApiClient();
        var (email, password) = await factory.CreateUserAsync();

        for (var i = 0; i < 5; i++)
        {
            (await client.PostLoginAsync(email, "wrong-password")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await client.PostLoginAsync(email, password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        using var client = await factory.CreateStaffClientAsync();

        var response = await client.PostAsync("/api/v1/auth/logout");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetJsonAsync<MeResponse>("/api/v1/auth/me")).IsAuthenticated.ShouldBeFalse();
        (await client.GetAsync("/api/v1/requests")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Antiforgery_token_issued_before_sign_in_is_replaced_on_sign_in()
    {
        using var client = factory.CreateApiClient();
        await client.EnsureAntiforgeryAsync();

        var response = await client.PostLoginAsync(DemoUsersOptions.StaffUserName, ApiFactory.StaffPassword);

        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));

        // A mutating call right after sign-in succeeds, which needs the user-bound token.
        var create = await client.PostAsync("/api/v1/requests", new { description = "Council agendas for 2026.", receivedDate = "2026-12-01" });
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
    }
}
