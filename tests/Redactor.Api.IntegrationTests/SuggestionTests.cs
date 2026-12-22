using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Domain.Documents;
using Redactor.Infrastructure.Identity;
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

    // Three emails: two are the same address (case differs), one is another address.
    private static readonly byte[] Repeats = TestPdfs.Text(
        ["Reply to pat.example@example.org today.", "Copy: other.person@example.org"],
        ["Again: Pat.Example@example.org", "Thanks."]);

    [Fact]
    public async Task Accepting_a_suggestion_records_the_reviewer_and_starts_the_review()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, list) = await ReadyDocumentAsync(client, Letter);
        list.DocumentStatus.ShouldBe("ReadyForReview");
        list.CanReview.ShouldBeTrue();
        list.Progress.ShouldBe(new ReviewProgressResponse(3, 3, 0, 0));
        var ssn = list.Suggestions.Single(s => s.Category == "SSN");

        var decision = await DecideAsync(client, ssn, "Accepted");

        var updated = decision.Updated.ShouldHaveSingleItem();
        updated.Id.ShouldBe(ssn.Id);
        updated.Status.ShouldBe("Accepted");
        updated.DecidedByUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        updated.DecidedAtUtc.ShouldNotBeNull();
        updated.RowVersion.ShouldNotBe(ssn.RowVersion);
        decision.DocumentStatus.ShouldBe("InReview");
        decision.Progress.ShouldBe(new ReviewProgressResponse(3, 2, 1, 0));

        (await client.GetJsonAsync<DocumentResponse>($"/api/v1/documents/{documentId}")).Status.ShouldBe("InReview");
    }

    [Fact]
    public async Task A_decision_can_be_changed_and_undone()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (_, list) = await ReadyDocumentAsync(client, Letter);
        var phone = list.Suggestions.Single(s => s.Category == "PHONE");

        var rejected = (await DecideAsync(client, phone, "Rejected")).Updated.Single();
        rejected.Status.ShouldBe("Rejected");

        var undone = await DecideAsync(client, rejected, "Pending");

        undone.Updated.Single().Status.ShouldBe("Pending");
        undone.Updated.Single().DecidedByUserName.ShouldBeNull();
        undone.DocumentStatus.ShouldBe("InReview");
        undone.Progress.Pending.ShouldBe(3);
    }

    [Fact]
    public async Task A_decision_made_with_a_stale_token_conflicts()
    {
        using var first = await factory.CreateStaffClientAsync();
        using var second = await factory.CreateSupervisorClientAsync();
        var (_, list) = await ReadyDocumentAsync(first, Letter);
        var email = list.Suggestions.Single(s => s.Category == "EMAIL");

        await DecideAsync(first, email, "Accepted");
        var response = await second.PatchAsync($"/api/v1/suggestions/{email.Id}", new { status = "Rejected", rowVersion = email.RowVersion });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("changed by someone else");
    }

    [Theory]
    [InlineData("Maybe", "AAAAAAAAB9E=")]
    [InlineData("Accepted", "not-a-token")]
    [InlineData("Accepted", "")]
    public async Task A_malformed_decision_is_rejected(string status, string rowVersion)
    {
        using var client = await factory.CreateStaffClientAsync();
        var (_, list) = await ReadyDocumentAsync(client, Letter);

        var response = await client.PatchAsync($"/api/v1/suggestions/{list.Suggestions[0].Id}", new { status, rowVersion });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deciding_an_unknown_suggestion_is_not_found()
    {
        using var client = await factory.CreateStaffClientAsync();

        var response = await client.PatchAsync("/api/v1/suggestions/999999999", new { status = "Accepted", rowVersion = "AAAAAAAAB9E=" });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Decisions_are_refused_once_the_document_is_submitted()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, list) = await ReadyDocumentAsync(client, Letter);
        await SetDocumentStatusAsync(documentId, DocumentStatus.Submitted);

        var response = await client.PatchAsync(
            $"/api/v1/suggestions/{list.Suggestions[0].Id}",
            new { status = "Accepted", rowVersion = list.Suggestions[0].RowVersion });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("not open for review");
        (await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions")).CanReview.ShouldBeFalse();
    }

    [Fact]
    public async Task Repeated_values_share_an_occurrence_group()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (_, list) = await ReadyDocumentAsync(client, Repeats);

        list.Suggestions.Count.ShouldBe(3);
        var (first, other, again) = (list.Suggestions[0], list.Suggestions[1], list.Suggestions[2]);
        first.OccurrenceCount.ShouldBe(2);
        again.OccurrenceGroupId.ShouldBe(first.OccurrenceGroupId);
        other.OccurrenceCount.ShouldBe(1);
        other.OccurrenceGroupId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task Accept_all_occurrences_accepts_pending_repeats_and_keeps_rejections()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, list) = await ReadyDocumentAsync(client, Repeats);
        var (first, other, again) = (list.Suggestions[0], list.Suggestions[1], list.Suggestions[2]);

        var all = await AcceptAllAsync(client, first);

        all.Updated.Select(s => (s.Id, s.Status)).ShouldBe([(first.Id, "Accepted"), (again.Id, "Accepted")]);
        all.Skipped.ShouldBe(0);
        all.Progress.ShouldBe(new ReviewProgressResponse(3, 1, 2, 0));
        all.DocumentStatus.ShouldBe("InReview");

        // Reject one occurrence on purpose; accepting all again from the other leaves it rejected.
        var fresh = (await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions")).Suggestions;
        await DecideAsync(client, fresh[2], "Rejected");
        await DecideAsync(client, fresh[0], "Pending");
        fresh = (await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions")).Suggestions;

        var again2 = await AcceptAllAsync(client, fresh[0]);

        again2.Skipped.ShouldBe(1);
        again2.Updated.Select(s => s.Status).ShouldBe(["Accepted", "Rejected"]);
        fresh.Single(s => s.Id == other.Id).Status.ShouldBe("Pending");
    }

    [Fact]
    public async Task Decisions_are_audited_without_the_values()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, list) = await ReadyDocumentAsync(client, Repeats);
        await DecideAsync(client, list.Suggestions[1], "Rejected");
        await AcceptAllAsync(client, list.Suggestions[0]);

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={documentId}")).Items;

        var decide = events.Single(e => e.Action == "suggestion.decide");
        decide.ActorRole.ShouldBe("Staff");
        decide.EntityId.ShouldBe(list.Suggestions[1].Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        decide.DetailsJson.ShouldContain("\"from\":\"Pending\"");
        decide.DetailsJson.ShouldContain("\"to\":\"Rejected\"");
        decide.DetailsJson.ShouldContain("\"documentStatus\":\"InReview\"");

        var acceptAll = events.Single(e => e.Action == "suggestion.accept_all");
        acceptAll.DetailsJson.ShouldContain("\"occurrences\":2");
        acceptAll.DetailsJson.ShouldContain("\"documentStatus\":null");

        foreach (var e in events.Where(e => e.Action.StartsWith("suggestion.", StringComparison.Ordinal)))
        {
            e.DetailsJson.ShouldNotContain("example.org", Case.Insensitive);
            e.DetailsJson.ShouldNotContain("pat.", Case.Insensitive);
        }
    }

    [Fact]
    public async Task A_document_whose_review_has_not_started_can_be_processed_again_but_not_once_it_has()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, list) = await ReadyDocumentAsync(client, Letter);

        (await client.PostAsync($"/api/v1/documents/{documentId}/reprocess")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await WaitForStatusAsync(client, documentId, "ReadyForReview");
        var fresh = await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions");
        fresh.Suggestions.Count.ShouldBe(3);
        fresh.Suggestions.Select(s => s.Id).ShouldNotContain(list.Suggestions[0].Id);

        await DecideAsync(client, fresh.Suggestions[0], "Accepted");

        (await client.PostAsync($"/api/v1/documents/{documentId}/reprocess")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<(int DocumentId, SuggestionListResponse List)> ReadyDocumentAsync(TestApiClient client, byte[] pdf)
    {
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, pdf);
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");
        return (document.Id, await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{document.Id}/suggestions"));
    }

    private static async Task<SuggestionDecisionResponse> DecideAsync(TestApiClient client, SuggestionResponse suggestion, string status)
    {
        var response = await client.PatchAsync($"/api/v1/suggestions/{suggestion.Id}", new { status, rowVersion = suggestion.RowVersion });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SuggestionDecisionResponse>(TestApiClient.Json))!;
    }

    private static async Task<SuggestionDecisionResponse> AcceptAllAsync(TestApiClient client, SuggestionResponse suggestion)
    {
        var response = await client.PostAsync($"/api/v1/suggestions/{suggestion.Id}/accept-all-occurrences", new { rowVersion = suggestion.RowVersion });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SuggestionDecisionResponse>(TestApiClient.Json))!;
    }

    private async Task SetDocumentStatusAsync(int documentId, DocumentStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedactorDbContext>();
        await db.Documents.Where(d => d.Id == documentId).ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, status));
    }
}
