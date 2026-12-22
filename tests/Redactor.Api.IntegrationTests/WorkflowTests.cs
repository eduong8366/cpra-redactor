using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Domain.Security;
using Redactor.Infrastructure.Documents;
using Redactor.Infrastructure.Identity;
using Redactor.Tests.Shared;
using static Redactor.Api.IntegrationTests.DocumentTests;

namespace Redactor.Api.IntegrationTests;

/// <summary>Submit, approve and return, then the verified export and its download.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WorkflowTests(ApiFactory factory)
{
    private static readonly byte[] Letter = TestPdfs.Text(
        ["Dear Pat Jones,", "Call 916-555-0123 about the visit.", "Pat Jones was seen on Monday."],
        ["SSN on file: 123-45-6789", "Nothing else here."]);

    [Fact]
    public async Task A_review_with_pending_suggestions_cannot_be_submitted()
    {
        using var staff = await factory.CreateStaffClientAsync();
        var (documentId, _, list) = await ReadyAsync(staff);
        list.Suggestions.ShouldNotBeEmpty();

        var workflow = await staff.GetJsonAsync<WorkflowResponse>($"/api/v1/documents/{documentId}/workflow");
        workflow.CanSubmit.ShouldBeFalse();
        workflow.Pending.ShouldBe(list.Suggestions.Count);

        var response = await staff.PostAsync($"/api/v1/documents/{documentId}/submit");
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("still pending");
    }

    [Fact]
    public async Task A_submitted_review_is_closed_to_decisions_and_staff_cannot_approve_or_export()
    {
        using var staff = await factory.CreateStaffClientAsync();
        var (documentId, list) = await DecidedAsync(staff);

        var submitted = await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        submitted.Status.ShouldBe("Submitted");
        submitted.SubmittedByUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        submitted.CanDecide.ShouldBeFalse();

        var suggestion = (await staff.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions")).Suggestions[0];
        (await staff.PatchAsync($"/api/v1/suggestions/{suggestion.Id}", new { status = "Pending", rowVersion = suggestion.RowVersion }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await staff.PostAsync($"/api/v1/documents/{documentId}/approve", new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await staff.PostAsync($"/api/v1/documents/{documentId}/return", new { comment = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await staff.PostAsync($"/api/v1/documents/{documentId}/exports")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        list.Suggestions.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_supervisor_who_submitted_cannot_approve_but_another_can()
    {
        var (email, password) = await factory.CreateUserAsync(Roles.Supervisor);
        using var submitter = await factory.SignedInAsync(email, password);
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(submitter);
        await PostOkAsync<WorkflowResponse>(submitter, $"/api/v1/documents/{documentId}/submit");

        var own = await submitter.GetJsonAsync<WorkflowResponse>($"/api/v1/documents/{documentId}/workflow");
        own.CanDecide.ShouldBeFalse();
        own.CanReturn.ShouldBeTrue();
        own.CannotApproveReason.ShouldNotBeNull().ShouldContain("another supervisor");
        var refused = await submitter.PostAsync($"/api/v1/documents/{documentId}/approve", new { });
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var approved = await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { comment = "Looks complete." });
        approved.Status.ShouldBe("Approved");
        approved.CanExport.ShouldBeTrue();
        var approval = approved.Approvals.ShouldHaveSingleItem();
        approval.Decision.ShouldBe("Approved");
        approval.Comment.ShouldBe("Looks complete.");
        approval.DecidedByUserName.ShouldBe(DemoUsersOptions.SupervisorUserName);
    }

    [Fact]
    public async Task A_return_needs_a_comment_reopens_review_and_keeps_the_comment_out_of_the_audit_log()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(staff);
        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");

        var missing = await supervisor.PostAsync($"/api/v1/documents/{documentId}/return", new { comment = " " });
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await missing.Content.ReadFromJsonAsync<ValidationProblemResponse>(TestApiClient.Json))!.Errors.ShouldContainKey("comment");

        var returned = await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/return", new { comment = "Pat Jones on line 3 needs a box." });
        returned.Status.ShouldBe("Returned");
        returned.Approvals.Single().Comment.ShouldBe("Pat Jones on line 3 needs a box.");

        var list = await staff.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions");
        list.CanReview.ShouldBeTrue();
        (await staff.GetJsonAsync<WorkflowResponse>($"/api/v1/documents/{documentId}/workflow")).CanSubmit.ShouldBeTrue();

        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={documentId}")).Items;
        var audited = events.Single(e => e.Action == "document.return");
        audited.DetailsJson.ShouldContain("\"hasComment\":true");
        audited.DetailsJson.ShouldNotContain("Pat");
        events.ShouldContain(e => e.Action == "document.submit");
    }

    [Fact]
    public async Task Export_is_refused_before_approval()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(staff);

        var response = await supervisor.PostAsync($"/api/v1/documents/{documentId}/exports");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("not approved");
    }

    [Fact]
    public async Task An_approved_document_exports_verified_and_downloads_without_the_redacted_values()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, list) = await DecidedAsync(staff, nameToRedact: true);
        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { });

        var response = await supervisor.PostAsync($"/api/v1/documents/{documentId}/exports");
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var export = (await response.Content.ReadFromJsonAsync<ExportResponse>(TestApiClient.Json))!;

        export.VerificationPassed.ShouldBeTrue(string.Join("; ", export.Report.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}")));
        export.CanDownload.ShouldBeTrue();
        export.Engine.ShouldContain("pdfSweep");
        export.RedactionCount.ShouldBe(list.Suggestions.Where(s => s.Status == "Accepted").Sum(s => s.Regions.Count));
        export.Report.Checks.Select(c => c.Id).ShouldContain("raw.bytes");
        (await staff.GetJsonAsync<DocumentResponse>($"/api/v1/documents/{documentId}")).Status.ShouldBe("Exported");

        var file = await staff.GetAsync($"/api/v1/exports/{export.Id}/file");
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        file.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("letter-redacted.pdf");
        file.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var text = new PdfPigExtractor().Extract(await file.Content.ReadAsByteArrayAsync()).Text;
        text.ShouldNotContain("123-45-6789");
        text.ShouldNotContain("Dear Pat Jones");
        text.ShouldContain("Pat Jones was seen on Monday.");
        text.ShouldContain("Nothing else here.");

        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={documentId}")).Items;
        events.Single(e => e.Action == "export.create").DetailsJson.ShouldContain("\"passed\":true");
        events.ShouldContain(e => e.Action == "export.download" && e.EntityId == export.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        events.Where(e => e.Action.StartsWith("export.", StringComparison.Ordinal)).ShouldAllBe(e => !e.DetailsJson.Contains("6789"));
    }

    [Fact]
    public async Task A_returned_document_withdraws_its_export_and_needs_a_new_one()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(staff);
        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { });
        var first = await PostCreatedAsync<ExportResponse>(supervisor, $"/api/v1/documents/{documentId}/exports");

        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/return", new { comment = "One more pass." });

        var stale = await staff.GetAsync($"/api/v1/exports/{first.Id}/file");
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await staff.GetJsonAsync<ExportResponse>($"/api/v1/exports/{first.Id}")).CanDownload.ShouldBeFalse();
        (await supervisor.PostAsync($"/api/v1/documents/{documentId}/exports")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { });
        (await staff.GetAsync($"/api/v1/exports/{first.Id}/file")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var second = await PostCreatedAsync<ExportResponse>(supervisor, $"/api/v1/documents/{documentId}/exports");

        var workflow = await staff.GetJsonAsync<WorkflowResponse>($"/api/v1/documents/{documentId}/workflow");
        workflow.Exports.Select(e => (e.Id, e.CanDownload)).ShouldBe([(second.Id, true), (first.Id, false)]);
        workflow.Approvals.Select(a => a.Decision).ShouldBe(["Approved", "Returned", "Approved"]);
    }

    [Fact]
    public async Task A_box_over_no_text_is_exported_and_verified()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(staff);
        await staff.PostAsync($"/api/v1/documents/{documentId}/suggestions", new { category = "MEDICAL", area = new { pageNumber = 2, x0 = 300.0, y0 = 40.0, x1 = 420.0, y1 = 90.0 } });
        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { });

        var export = await PostCreatedAsync<ExportResponse>(supervisor, $"/api/v1/documents/{documentId}/exports");

        export.VerificationPassed.ShouldBeTrue();
        export.Report.Checks.Single(c => c.Id == "boxes.drawn").Passed.ShouldBeTrue();
    }

    [Fact]
    public async Task The_retention_purge_deletes_exports_and_their_files()
    {
        using var staff = await factory.CreateStaffClientAsync();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var (documentId, _) = await DecidedAsync(staff);
        await PostOkAsync<WorkflowResponse>(staff, $"/api/v1/documents/{documentId}/submit");
        await PostOkAsync<WorkflowResponse>(supervisor, $"/api/v1/documents/{documentId}/approve", new { });
        var export = await PostCreatedAsync<ExportResponse>(supervisor, $"/api/v1/documents/{documentId}/exports");
        var exportFiles = Directory.GetFiles(Path.Combine(factory.StorageRoot, "exports"));
        exportFiles.ShouldNotBeEmpty();

        await factory.ExecuteSqlAsync($"UPDATE Documents SET PurgeAfterUtc = '2000-01-01' WHERE Id = {documentId}");
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DocumentService>().PurgeExpiredAsync();
        }

        (await supervisor.GetAsync($"/api/v1/exports/{export.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Directory.GetFiles(Path.Combine(factory.StorageRoot, "exports")).Length.ShouldBe(exportFiles.Length - 1);
    }

    /// <summary>A processed document whose rule suggestions are all decided (the phone rejected, the rest accepted).</summary>
    private static async Task<(int DocumentId, SuggestionListResponse List)> DecidedAsync(TestApiClient client, bool nameToRedact = false)
    {
        var (documentId, text, list) = await ReadyAsync(client);
        foreach (var suggestion in list.Suggestions)
        {
            var status = suggestion.Category == "PHONE" ? "Rejected" : "Accepted";
            var response = await client.PatchAsync($"/api/v1/suggestions/{suggestion.Id}", new { status, rowVersion = suggestion.RowVersion });
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        }

        if (nameToRedact)
        {
            var start = text.IndexOf("Pat Jones", StringComparison.Ordinal);
            var added = await client.PostAsync($"/api/v1/documents/{documentId}/suggestions", new { category = "PERSON_NAME", ranges = new[] { new { start, end = start + 9 } } });
            added.StatusCode.ShouldBe(HttpStatusCode.OK, await added.Content.ReadAsStringAsync());
        }

        return (documentId, await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{documentId}/suggestions"));
    }

    private static async Task<(int DocumentId, string Text, SuggestionListResponse List)> ReadyAsync(TestApiClient client)
    {
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, Letter);
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");
        var text = (await client.GetJsonAsync<DocumentTextResponse>($"/api/v1/documents/{document.Id}/text")).Text;
        return (document.Id, text, await client.GetJsonAsync<SuggestionListResponse>($"/api/v1/documents/{document.Id}/suggestions"));
    }

    private static async Task<T> PostOkAsync<T>(TestApiClient client, string path, object? body = null)
    {
        var response = await client.PostAsync(path, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(TestApiClient.Json))!;
    }

    private static async Task<T> PostCreatedAsync<T>(TestApiClient client, string path)
    {
        var response = await client.PostAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(TestApiClient.Json))!;
    }
}
