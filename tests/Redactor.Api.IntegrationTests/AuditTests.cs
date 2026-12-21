using System.Net;
using Microsoft.Data.SqlClient;
using Redactor.Api.IntegrationTests.Infrastructure;

namespace Redactor.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class AuditTests(ApiFactory factory)
{
    [Fact]
    public async Task Sign_in_and_sign_out_are_audited()
    {
        var (email, password) = await factory.CreateUserAsync();
        using var client = await factory.SignedInAsync(email, password);
        (await client.PostAsync("/api/v1/auth/logout")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=100")).Items;

        var mine = events.Where(e => e.ActorUserName == email).Select(e => e.Action).ToList();
        mine.ShouldContain("auth.login");
        mine.ShouldContain("auth.logout");
    }

    [Fact]
    public async Task Failed_sign_in_is_audited_without_the_typed_email()
    {
        using var client = factory.CreateApiClient();
        var typed = $"typo-{Guid.NewGuid():N}@demo.test";
        (await client.PostLoginAsync(typed, "whatever-password")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=100")).Items;

        events.ShouldContain(e => e.Action == "auth.login_failed" && e.DetailsJson.Contains("unknown_user"));
        events.ShouldAllBe(e => !e.DetailsJson.Contains(typed) && e.EntityId != typed);
    }

    [Fact]
    public async Task Events_are_returned_newest_first_with_paging()
    {
        using var supervisor = await factory.CreateSupervisorClientAsync();

        var page = await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>("/api/v1/audit?pageSize=3");

        page.Items.Count.ShouldBeLessThanOrEqualTo(3);
        page.Items.Select(e => e.Id).ShouldBeInOrder(SortDirection.Descending);
        page.Total.ShouldBeGreaterThanOrEqualTo(page.Items.Count);
    }

    [Fact]
    public async Task Concurrent_writers_keep_the_chain_valid()
    {
        using var staff = await factory.CreateStaffClientAsync();

        var creates = Enumerable.Range(0, 12).Select(i =>
            staff.PostAsync("/api/v1/requests", new { description = $"Parallel request {i}", receivedDate = "2026-12-01" }));
        var responses = await Task.WhenAll(creates);

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var chain = await supervisor.GetJsonAsync<ChainResponse>("/api/v1/audit/verify-chain");
        chain.IsValid.ShouldBeTrue(chain.Reason);
    }

    [Theory]
    [InlineData("UPDATE dbo.AuditEvents SET Action = 'tampered'")]
    [InlineData("DELETE FROM dbo.AuditEvents")]
    public async Task The_database_rejects_updates_and_deletes_of_audit_events(string sql)
    {
        // Make sure there is at least one row to touch.
        using var _ = await factory.CreateStaffClientAsync();

        var ex = await Should.ThrowAsync<SqlException>(() => factory.ExecuteSqlAsync(sql));

        ex.Number.ShouldBe(51001);
    }
}

/// <summary>Uses its own database, because tampering breaks the chain for every later check.</summary>
public sealed class TamperedAuditFactory : ApiFactory
{
    protected override string DatabasePrefix => "RedactorTamperTests";
}

public sealed class AuditTamperingTests(TamperedAuditFactory factory) : IClassFixture<TamperedAuditFactory>
{
    [Fact]
    public async Task Verification_finds_a_row_edited_behind_the_trigger()
    {
        using var supervisor = await factory.CreateSupervisorClientAsync();
        using (await factory.CreateStaffClientAsync())
        {
        }

        (await supervisor.GetJsonAsync<ChainResponse>("/api/v1/audit/verify-chain")).IsValid.ShouldBeTrue();

        // An administrator could disable the trigger; the hash chain still exposes the edit.
        await factory.ExecuteSqlAsync("""
            DISABLE TRIGGER dbo.TR_AuditEvents_AppendOnly ON dbo.AuditEvents;
            UPDATE dbo.AuditEvents SET ActorRole = 'Supervisor' WHERE Id = 2;
            ENABLE TRIGGER dbo.TR_AuditEvents_AppendOnly ON dbo.AuditEvents;
            """);

        var chain = await supervisor.GetJsonAsync<ChainResponse>("/api/v1/audit/verify-chain");

        chain.IsValid.ShouldBeFalse();
        chain.FirstInvalidId.ShouldBe(2);
        chain.Reason.ShouldNotBeNullOrEmpty();
    }
}
