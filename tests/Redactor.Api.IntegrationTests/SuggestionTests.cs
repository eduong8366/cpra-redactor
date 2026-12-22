using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Infrastructure.Persistence;
using Redactor.Tests.Shared;
using static Redactor.Api.IntegrationTests.DocumentTests;

namespace Redactor.Api.IntegrationTests;

/// <summary>Rule detection runs with extraction; suggestions are served as offsets and page regions.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class SuggestionTests(ApiFactory factory)
{
    private static readonly byte[] Letter = TestPdfs.Text(
        ["Dear resident,", "Call 916-555-0123 or write to pat.example@example.org.", "Case number: 911-52-8131"],
        ["SSN on file: 123-45-6789", "Nothing else here."]);

    [Fact]
    public async Task Rules_run_with_extraction_and_suggestions_point_into_the_text()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, Letter);
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");

        var list = await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{document.Id}/suggestions");
        var text = (await client.GetJsonAsync<DocumentTextResponse>($"/api/v1/documents/{document.Id}/text")).Text;

        var run = list.Runs.ShouldHaveSingleItem();
        run.Kind.ShouldBe("Rules");
        run.Version.ShouldBe("rules-1");
        run.SuggestionCount.ShouldBe(3);

        list.Suggestions.Select(s => (s.Category, text[s.CharStart..s.CharEnd])).ShouldBe(
        [
            ("PHONE", "916-555-0123"),
            ("EMAIL", "pat.example@example.org"),
            ("SSN", "123-45-6789"),
        ]);

        var ssn = list.Suggestions[2];
        ssn.CategoryName.ShouldBe("Social Security number");
        ssn.Source.ShouldBe("Rule");
        ssn.DetectorId.ShouldBe("rule:ssn");
        ssn.Status.ShouldBe("Pending");
        ssn.Confidence.ShouldBe(0.95);
        ssn.Segments.ShouldBe([new SpanResponse(ssn.CharStart, ssn.CharEnd)]);
        ssn.Reason.ShouldNotContain("123");
        var region = ssn.Regions.ShouldHaveSingleItem();
        region.PageNumber.ShouldBe(2);
        region.X1.ShouldBeGreaterThan(region.X0);
        region.Y1.ShouldBeGreaterThan(region.Y0);
    }

    [Fact]
    public async Task Detection_is_audited_with_counts_only()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, Letter);
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={document.Id}")).Items;

        var detect = events.Single(e => e.Action == "document.detect");
        detect.ActorRole.ShouldBe("System");
        detect.DetailsJson.ShouldContain("\"suggestionCount\":3");
        detect.DetailsJson.ShouldContain("\"SSN\":1");
        detect.DetailsJson.ShouldNotContain("6789");
        detect.DetailsJson.ShouldNotContain("example.org");
    }

    [Fact]
    public async Task Suggestions_of_an_unknown_document_are_not_found()
    {
        using var client = await factory.CreateStaffClientAsync();

        (await client.GetAsync("/api/v1/documents/999999/suggestions")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_a_document_removes_its_suggestions()
    {
        using var staff = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(staff);
        var document = await UploadAsync(staff, requestId, Letter);
        await WaitForStatusAsync(staff, document.Id, "ReadyForReview");
        (await staff.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{document.Id}/suggestions")).Suggestions.ShouldNotBeEmpty();

        using var supervisor = await factory.CreateSupervisorClientAsync();
        (await supervisor.DeleteAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await staff.GetAsync($"/api/v1/documents/{document.Id}/suggestions")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedactorDbContext>();
        db.Suggestions.Count(s => s.DocumentId == document.Id).ShouldBe(0);
        db.DetectionRuns.Count(r => r.DocumentId == document.Id).ShouldBe(0);
    }
}
