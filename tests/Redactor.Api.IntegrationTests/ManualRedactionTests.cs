using System.Globalization;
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

/// <summary>Redactions a reviewer adds by selecting text or drawing a box, and removing them again.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ManualRedactionTests(ApiFactory factory)
{
    private static readonly byte[] Letter = TestPdfs.Text(
        ["Dear Pat Jones,", "Call 916-555-0123 about the visit.", "Pat Jones was seen on Monday."],
        ["SSN on file: 123-45-6789", "Nothing else here."]);

    [Fact]
    public async Task A_text_selection_becomes_an_accepted_manual_redaction()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, list) = await ReadyAsync(client);
        var start = text.IndexOf("Pat Jones", StringComparison.Ordinal);

        var result = await AddAsync(client, documentId, new { category = "PERSON_NAME", ranges = new[] { new { start, end = start + 9 } } });

        var added = result.Updated.ShouldHaveSingleItem();
        text[added.CharStart..added.CharEnd].ShouldBe("Pat Jones");
        added.Source.ShouldBe("Manual");
        added.DetectorId.ShouldBe("manual:text");
        added.Status.ShouldBe("Accepted");
        added.DecidedByUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        added.Confidence.ShouldBeNull();
        added.Regions.ShouldHaveSingleItem().PageNumber.ShouldBe(1);
        result.Skipped.ShouldBe(0);
        result.DocumentStatus.ShouldBe("InReview");
        result.Progress.ShouldBe(new ReviewProgressResponse(list.Suggestions.Count + 1, list.Suggestions.Count, 1, 0));
    }

    [Fact]
    public async Task Whitespace_around_a_selection_is_trimmed()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, _) = await ReadyAsync(client);
        var start = text.IndexOf(" Pat Jones,", StringComparison.Ordinal);

        var added = (await AddAsync(client, documentId, new { category = "PERSON_NAME", ranges = new[] { new { start, end = start + 10 } } })).Updated.Single();

        text[added.CharStart..added.CharEnd].ShouldBe("Pat Jones");
    }

    [Fact]
    public async Task Marking_every_match_at_once_puts_them_in_one_occurrence_group()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, _) = await ReadyAsync(client);
        var first = text.IndexOf("Pat Jones", StringComparison.Ordinal);
        var second = text.IndexOf("Pat Jones", first + 1, StringComparison.Ordinal);

        var result = await AddAsync(client, documentId, new
        {
            category = "PERSON_NAME",
            ranges = new[] { new { start = first, end = first + 9 }, new { start = second, end = second + 9 } },
        });

        result.Updated.Count.ShouldBe(2);
        result.Updated.ShouldAllBe(s => s.OccurrenceCount == 2);
        result.Updated[1].OccurrenceGroupId.ShouldBe(result.Updated[0].OccurrenceGroupId);
    }

    [Fact]
    public async Task Text_already_marked_in_the_category_is_skipped_or_refused()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, list) = await ReadyAsync(client);
        var phone = list.Suggestions.Single(s => s.Category == "PHONE");
        var name = text.IndexOf("Pat Jones", StringComparison.Ordinal);

        // The rule already found the phone number: the same text as PHONE is not added again.
        var response = await client.PostAsync(
            $"/api/v1/documents/{documentId}/suggestions",
            new { category = "PHONE", ranges = new[] { new { start = phone.CharStart, end = phone.CharEnd } } });
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("Already marked");

        // In a batch, the new range is added and the repeat is counted.
        var result = await AddAsync(client, documentId, new
        {
            category = "PHONE",
            ranges = new[] { new { start = phone.CharStart, end = phone.CharEnd }, new { start = name, end = name + 9 } },
        });
        result.Updated.Count.ShouldBe(1);
        result.Skipped.ShouldBe(1);

        // The same text in another category is a different redaction.
        (await AddAsync(client, documentId, new { category = "FINANCIAL_ACCT", ranges = new[] { new { start = phone.CharStart, end = phone.CharEnd } } }))
            .Updated.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_box_redacts_the_letters_inside_it_and_keeps_the_drawn_rectangle()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, list) = await ReadyAsync(client);
        var ssn = list.Suggestions.Single(s => s.Category == "SSN").Regions.Single();
        var area = new { pageNumber = 2, x0 = ssn.X0 - 2, y0 = ssn.Y0 - 2, x1 = ssn.X1 + 2, y1 = ssn.Y1 + 2 };

        var added = (await AddAsync(client, documentId, new { category = "FINANCIAL_ACCT", area })).Updated.Single();

        added.DetectorId.ShouldBe("manual:area");
        added.Segments.Select(s => text[s.Start..s.End]).ShouldBe(["123-45-6789"]);
        var region = added.Regions.ShouldHaveSingleItem();
        region.PageNumber.ShouldBe(2);
        region.X0.ShouldBe(area.x0, 0.001);
        region.Y1.ShouldBe(area.y1, 0.001);
    }

    [Fact]
    public async Task A_box_over_no_text_has_no_segments_and_is_never_grouped()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, _, _) = await ReadyAsync(client);

        var first = (await AddAsync(client, documentId, new { category = "MEDICAL", area = new { pageNumber = 2, x0 = 300.0, y0 = 40.0, x1 = 420.0, y1 = 90.0 } })).Updated.Single();
        var second = (await AddAsync(client, documentId, new { category = "MEDICAL", area = new { pageNumber = 2, x0 = 300.0, y0 = 100.0, x1 = 420.0, y1 = 150.0 } })).Updated.Single();

        first.Segments.ShouldBeEmpty();
        first.CharStart.ShouldBe(first.CharEnd);
        first.OccurrenceCount.ShouldBe(1);
        second.OccurrenceGroupId.ShouldBe(second.Id);
    }

    [Fact]
    public async Task A_box_past_the_page_edge_is_clamped_to_the_page()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, _, _) = await ReadyAsync(client);

        var added = (await AddAsync(client, documentId, new { category = "MEDICAL", area = new { pageNumber = 1, x0 = 5000.0, y0 = -20.0, x1 = 500.0, y1 = 30.0 } })).Updated.Single();

        var region = added.Regions.Single();
        region.X0.ShouldBe(500);
        region.Y0.ShouldBe(0);
        region.X1.ShouldBeLessThanOrEqualTo(612);
    }

    public static TheoryData<string> InvalidBodies => new()
    {
        """{"category":"NOT_A_CATEGORY","ranges":[{"start":0,"end":4}]}""",
        """{"ranges":[{"start":0,"end":4}]}""",
        """{"category":"SSN"}""",
        """{"category":"SSN","ranges":[]}""",
        """{"category":"SSN","ranges":[{"start":0,"end":4}],"area":{"pageNumber":1,"x0":0,"y0":0,"x1":50,"y1":50}}""",
        """{"category":"SSN","ranges":[{"start":0,"end":999999}]}""",
        """{"category":"SSN","ranges":[{"start":4,"end":4}]}""",
        """{"category":"SSN","area":{"pageNumber":9,"x0":0,"y0":0,"x1":50,"y1":50}}""",
        """{"category":"SSN","area":{"pageNumber":1,"x0":10,"y0":10,"x1":11,"y1":50}}""",
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task An_invalid_manual_redaction_is_rejected(string body)
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, _, _) = await ReadyAsync(client);

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await client.Http.PostAsync(new Uri($"/api/v1/documents/{documentId}/suggestions", UriKind.Relative), content);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_selection_of_spaces_only_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, _) = await ReadyAsync(client);
        var space = text.IndexOf(' ', StringComparison.Ordinal);

        var response = await client.PostAsync($"/api/v1/documents/{documentId}/suggestions", new { category = "SSN", ranges = new[] { new { start = space, end = space + 1 } } });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("only spaces");
    }

    [Fact]
    public async Task Manual_redactions_are_refused_for_unknown_and_submitted_documents()
    {
        using var client = await factory.CreateStaffClientAsync();
        var body = new { category = "SSN", ranges = new[] { new { start = 0, end = 4 } } };
        (await client.PostAsync("/api/v1/documents/999999/suggestions", body)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var (documentId, _, _) = await ReadyAsync(client);
        await SetDocumentStatusAsync(documentId, DocumentStatus.Submitted);

        var response = await client.PostAsync($"/api/v1/documents/{documentId}/suggestions", body);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("not open for review");
    }

    [Fact]
    public async Task A_manual_redaction_can_be_removed_but_a_rule_suggestion_cannot()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, list) = await ReadyAsync(client);
        var start = text.IndexOf("Monday", StringComparison.Ordinal);
        var added = (await AddAsync(client, documentId, new { category = "DOB", ranges = new[] { new { start, end = start + 6 } } })).Updated.Single();

        var response = await client.DeleteAsync(RemovePath(added));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = (await response.Content.ReadFromJsonAsync<SuggestionDecisionResponse>(TestApiClient.Json))!;
        after.Updated.ShouldBeEmpty();
        after.Progress.Total.ShouldBe(list.Suggestions.Count);
        (await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions")).Suggestions
            .Select(s => s.Id).ShouldNotContain(added.Id);

        var rule = await client.DeleteAsync(RemovePath(list.Suggestions[0]));
        rule.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await rule.Content.ReadAsStringAsync()).ShouldContain("Only manual redactions");
    }

    [Fact]
    public async Task Removing_with_a_stale_token_conflicts()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, _) = await ReadyAsync(client);
        var start = text.IndexOf("Monday", StringComparison.Ordinal);
        var added = (await AddAsync(client, documentId, new { category = "DOB", ranges = new[] { new { start, end = start + 6 } } })).Updated.Single();
        (await client.PatchAsync($"/api/v1/suggestions/{added.Id}", new { status = "Rejected", rowVersion = added.RowVersion })).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.DeleteAsync(RemovePath(added))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await client.DeleteAsync($"/api/v1/suggestions/{added.Id}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Adding_and_removing_are_audited_without_the_text()
    {
        using var client = await factory.CreateStaffClientAsync();
        var (documentId, text, _) = await ReadyAsync(client);
        var start = text.IndexOf("Pat Jones", StringComparison.Ordinal);
        var added = (await AddAsync(client, documentId, new { category = "PERSON_NAME", ranges = new[] { new { start, end = start + 9 } } })).Updated.Single();
        (await client.DeleteAsync(RemovePath(added))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={documentId}")).Items;

        var add = events.Single(e => e.Action == "suggestion.add_manual");
        add.ActorRole.ShouldBe("Staff");
        add.DetailsJson.ShouldContain("\"kind\":\"Text\"");
        add.DetailsJson.ShouldContain("\"characterCount\":9");
        add.DetailsJson.ShouldContain($"\"suggestionIds\":[{added.Id}]");
        add.DetailsJson.ShouldContain("\"documentStatus\":\"InReview\"");

        var remove = events.Single(e => e.Action == "suggestion.remove_manual");
        remove.EntityId.ShouldBe(added.Id.ToString(CultureInfo.InvariantCulture));
        remove.DetailsJson.ShouldContain("\"status\":\"Accepted\"");

        foreach (var e in new[] { add, remove })
        {
            e.DetailsJson.ShouldNotContain("Pat", Case.Insensitive);
            e.DetailsJson.ShouldNotContain("Jones", Case.Insensitive);
        }
    }

    [Fact]
    public async Task The_categories_are_listed_for_the_picker()
    {
        using var client = await factory.CreateStaffClientAsync();

        var categories = await client.GetJsonAsync<List<CategoryResponse>>("/api/v1/categories");

        categories.Count.ShouldBe(9);
        categories.ShouldContain(new CategoryResponse("PERSON_NAME", "Name of a private person"));
    }

    private sealed record CategoryResponse(string Code, string DisplayName);

    private static string RemovePath(SuggestionResponse suggestion) =>
        $"/api/v1/suggestions/{suggestion.Id}?rowVersion={Uri.EscapeDataString(suggestion.RowVersion)}";

    private static async Task<(int DocumentId, string Text, SuggestionListResponse List)> ReadyAsync(TestApiClient client)
    {
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, Letter);
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");
        var text = (await client.GetJsonAsync<DocumentTextResponse>($"/api/v1/documents/{document.Id}/text")).Text;
        return (document.Id, text, await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{document.Id}/suggestions"));
    }

    private static async Task<SuggestionDecisionResponse> AddAsync(TestApiClient client, int documentId, object body)
    {
        var response = await client.PostAsync($"/api/v1/documents/{documentId}/suggestions", body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<SuggestionDecisionResponse>(TestApiClient.Json))!;
    }

    private async Task SetDocumentStatusAsync(int documentId, DocumentStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RedactorDbContext>();
        await db.Documents.Where(d => d.Id == documentId).ExecuteUpdateAsync(u => u.SetProperty(d => d.Status, status));
    }
}
