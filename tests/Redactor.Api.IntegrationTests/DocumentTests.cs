using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Infrastructure.Identity;
using Redactor.Tests.Shared;

namespace Redactor.Api.IntegrationTests;

/// <summary>Upload, validation, extraction by the background worker, and the document endpoints.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DocumentTests(ApiFactory factory)
{
    internal static async Task<int> CreateRequestAsync(TestApiClient client)
    {
        var response = await client.PostAsync("/api/v1/requests", new { description = $"Records {Guid.NewGuid():N}", receivedDate = "2027-01-15" });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!.Id;
    }

    internal static async Task<DocumentResponse> UploadAsync(TestApiClient client, int requestId, byte[] pdf, string fileName = "letter.pdf")
    {
        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", pdf, fileName);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DocumentResponse>(TestApiClient.Json))!;
    }

    internal static async Task<DocumentResponse> WaitForStatusAsync(TestApiClient client, int documentId, string status)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var document = await client.GetJsonAsync<DocumentResponse>($"/api/v1/documents/{documentId}");
            if (document.Status == status || DateTime.UtcNow > deadline)
            {
                document.Status.ShouldBe(status, document.FailureReason);
                return document;
            }

            await Task.Delay(100);
        }
    }

    private static async Task<string> RejectionAsync(TestApiClient client, int requestId, byte[] content, string fileName = "bad.pdf")
    {
        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", content, fileName);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemResponse>(TestApiClient.Json))!;
        return problem.Errors["file"].Single();
    }

    [Fact]
    public async Task A_text_pdf_is_stored_queued_and_extracted_by_the_worker()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var pdf = TestPdfs.Text(["Dear resident,", "Your permit is approved."], ["Second page"]);

        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", pdf, "permit letter.pdf");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<DocumentResponse>(TestApiClient.Json))!;
        response.Headers.Location!.AbsolutePath.ShouldBe($"/api/v1/documents/{created.Id}");
        created.RequestId.ShouldBe(requestId);
        created.FileName.ShouldBe("permit letter.pdf");
        created.PageCount.ShouldBe(2);
        created.SizeBytes.ShouldBe(pdf.Length);
        created.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(pdf)));
        created.UploadedByUserName.ShouldBe(DemoUsersOptions.StaffUserName);
        created.PurgeAfterUtc.ShouldBe(created.UploadedAtUtc.AddDays(7), TimeSpan.FromSeconds(1));

        var ready = await WaitForStatusAsync(client, created.Id, "ReadyForReview");
        ready.ProcessedAtUtc.ShouldNotBeNull();
        ready.FailureReason.ShouldBeNull();
    }

    [Fact]
    public async Task The_text_endpoint_returns_canonical_text_with_page_and_word_geometry()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, TestPdfs.Text(["Call 555-0100 today", "or write"], ["Page two"]));
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");

        var text = await client.GetJsonAsync<DocumentTextResponse>($"/api/v1/documents/{document.Id}/text");

        text.Text.ShouldBe("Call 555-0100 today\nor write\fPage two");
        text.Pages.Count.ShouldBe(2);
        text.Pages[1].ShouldBe(new DocumentPageResponse(2, TestPdfs.PageWidth, TestPdfs.PageHeight, 0, 29, 37));
        text.Words.Select(w => text.Text[w.CharStart..w.CharEnd]).ShouldBe(["Call", "555-0100", "today", "or", "write", "Page", "two"]);
        text.Words.Select(w => w.LineIndex).ShouldBe([0, 0, 0, 1, 1, 0, 0]);
        text.Words[0].X0.ShouldBe(72, tolerance: 1);
    }

    [Fact]
    public async Task The_file_endpoint_returns_the_original_bytes_without_caching()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var pdf = TestPdfs.OneLine("Original bytes");
        var document = await UploadAsync(client, requestId, pdf);

        var response = await client.GetAsync($"/api/v1/documents/{document.Id}/file");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(pdf);
    }

    [Fact]
    public async Task A_scanned_pdf_is_rejected_with_a_clear_message_and_not_stored()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var message = await RejectionAsync(client, requestId, TestPdfs.Scanned(2), "scan.pdf");

        message.ShouldContain("no text layer");
        message.ShouldContain("scanned");
        (await client.GetJsonAsync<List<DocumentResponse>>($"/api/v1/requests/{requestId}/documents")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Scanned_pages_inside_a_text_pdf_are_named_in_the_rejection()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var message = await RejectionAsync(client, requestId, TestPdfs.WithScannedPages(5, 2, 4));

        message.ShouldStartWith("Pages 2 and 4 have no text layer");
    }

    [Fact]
    public async Task A_blank_page_is_accepted()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var document = await UploadAsync(client, requestId, TestPdfs.WithBlankPage());

        (await WaitForStatusAsync(client, document.Id, "ReadyForReview")).PageCount.ShouldBe(2);
    }

    [Fact]
    public async Task An_encrypted_pdf_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        (await RejectionAsync(client, requestId, TestPdfs.Encrypted())).ShouldContain("password-protected or encrypted");
    }

    [Fact]
    public async Task A_pdf_over_the_page_limit_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        (await RejectionAsync(client, requestId, TestPdfs.Pages(31))).ShouldBe("The PDF has 31 pages. The limit is 30. Split it into smaller files.");
    }

    [Fact]
    public async Task A_file_that_is_not_a_pdf_is_rejected_whatever_its_name()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        (await RejectionAsync(client, requestId, "<html>hello</html>"u8.ToArray(), "fake.pdf")).ShouldBe("The file is not a PDF. Choose a PDF file.");
    }

    [Fact]
    public async Task A_damaged_pdf_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        (await RejectionAsync(client, requestId, "%PDF-1.7\nthis is not really a PDF"u8.ToArray())).ShouldContain("could not be read");
    }

    [Fact]
    public async Task An_empty_file_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        (await RejectionAsync(client, requestId, [])).ShouldBe("The file is empty. Choose a PDF file.");
    }

    [Fact]
    public async Task A_file_just_over_the_size_cap_is_rejected_with_the_limit()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var tooBig = new byte[ApiFactory.MaxFileBytes + 1];
        "%PDF-1.7"u8.CopyTo(tooBig);

        (await RejectionAsync(client, requestId, tooBig)).ShouldStartWith("The file is larger than 1 MB.");
    }

    [Fact]
    public async Task A_body_far_over_the_cap_is_refused_before_it_is_read()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", new byte[ApiFactory.MaxFileBytes * 2]);

        // Kestrel answers 413 from the request size limit. TestServer does not enforce that limit, so here the
        // multipart length limit stops the form from being read, which model binding reports as 400.
        response.StatusCode.ShouldBeOneOf(HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("larger than");
        (await client.GetJsonAsync<List<DocumentResponse>>($"/api/v1/requests/{requestId}/documents")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_form_without_a_file_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", TestPdfs.OneLine("x"), field: "attachment");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemResponse>(TestApiClient.Json))!;
        problem.Errors["file"].ShouldBe(["Choose a PDF file to upload."]);
    }

    [Fact]
    public async Task Uploading_to_a_missing_request_returns_404()
    {
        using var client = await factory.CreateStaffClientAsync();

        var response = await client.PostFileAsync("/api/v1/requests/999999/documents", TestPdfs.OneLine("x"));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/requests/999999/documents")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Path_parts_of_the_file_name_are_dropped()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);

        var document = await UploadAsync(client, requestId, TestPdfs.OneLine("x"), @"..\..\secret\memo.pdf");

        document.FileName.ShouldBe("memo.pdf");
    }

    [Fact]
    public async Task A_request_lists_its_documents_newest_first()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var first = await UploadAsync(client, requestId, TestPdfs.OneLine("first"), "first.pdf");
        var second = await UploadAsync(client, requestId, TestPdfs.OneLine("second"), "second.pdf");

        var list = await client.GetJsonAsync<List<DocumentResponse>>($"/api/v1/requests/{requestId}/documents");

        list.Select(d => d.Id).ShouldBe([second.Id, first.Id]);
    }

    [Fact]
    public async Task Upload_and_extraction_are_audited_without_the_file_name()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, TestPdfs.OneLine("Audit me"), "Jane Example medical.pdf");
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");

        using var supervisor = await factory.CreateSupervisorClientAsync();
        var events = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={document.Id}")).Items;

        var upload = events.Single(e => e.Action == "document.upload");
        upload.RequestId.ShouldBe(requestId);
        upload.ActorRole.ShouldBe("Staff");
        upload.DetailsJson.ShouldContain(document.Sha256);
        upload.DetailsJson.ShouldNotContain("Jane");

        var extract = events.Single(e => e.Action == "document.extract");
        extract.ActorRole.ShouldBe("System");
        extract.ActorUserId.ShouldBeNull();
        extract.DetailsJson.ShouldContain("\"pageCount\":1");
        extract.DetailsJson.ShouldNotContain("Audit me");
    }

    [Fact]
    public async Task Only_a_supervisor_can_delete_and_deleting_removes_the_file()
    {
        using var staff = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(staff);
        var document = await UploadAsync(staff, requestId, TestPdfs.OneLine("Delete me"));
        await WaitForStatusAsync(staff, document.Id, "ReadyForReview");
        Directory.GetFiles(factory.StorageRoot, "*.pdf", SearchOption.AllDirectories).Length.ShouldBeGreaterThan(0);
        var filesBefore = Directory.GetFiles(factory.StorageRoot, "*.pdf", SearchOption.AllDirectories).Length;

        (await staff.DeleteAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var supervisor = await factory.CreateSupervisorClientAsync();
        (await supervisor.DeleteAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await staff.GetAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await staff.GetAsync($"/api/v1/documents/{document.Id}/text")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await supervisor.DeleteAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Directory.GetFiles(factory.StorageRoot, "*.pdf", SearchOption.AllDirectories).Length.ShouldBe(filesBefore - 1);

        var audit = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={document.Id}")).Items;
        audit.ShouldContain(e => e.Action == "document.delete" && e.ActorRole == "Supervisor");
    }

    [Fact]
    public async Task Reprocessing_a_document_that_did_not_fail_is_rejected()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        var document = await UploadAsync(client, requestId, TestPdfs.OneLine("x"));
        await WaitForStatusAsync(client, document.Id, "ReadyForReview");

        var response = await client.PostAsync($"/api/v1/documents/{document.Id}/reprocess");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/v1/documents/1")]
    [InlineData("/api/v1/documents/1/file")]
    [InlineData("/api/v1/documents/1/text")]
    [InlineData("/api/v1/requests/1/documents")]
    public async Task Document_endpoints_require_sign_in(string path)
    {
        using var anonymous = factory.CreateApiClient();

        (await anonymous.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Upload_requires_the_antiforgery_header()
    {
        using var client = await factory.CreateStaffClientAsync();
        var requestId = await CreateRequestAsync(client);
        client.SendXsrfHeader = false;

        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", TestPdfs.OneLine("x"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("antiforgery");
    }
}
