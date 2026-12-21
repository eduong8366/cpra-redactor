using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Redactor.Api.IntegrationTests.Infrastructure;
using Redactor.Infrastructure.Documents;
using Redactor.Tests.Shared;

namespace Redactor.Api.IntegrationTests;

/// <summary>The API with the background worker switched off, so tests run queued jobs one at a time.</summary>
public sealed class ManualQueueApiFactory : ApiFactory
{
    protected override bool WorkerEnabled => false;

    protected override string DatabasePrefix => "RedactorQueueTests";

    /// <summary>Runs the next due job the way the worker would. Returns false when nothing was due.</summary>
    public async Task<bool> RunNextJobAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DocumentJobProcessor>().RunNextAsync(CancellationToken.None);
    }

    /// <summary>Runs jobs until none is due.</summary>
    public async Task DrainAsync()
    {
        while (await RunNextJobAsync())
        {
        }
    }

    /// <summary>Where the document store keeps a document's file.</summary>
    public string StoredPath(int documentId)
    {
        using var connection = new Microsoft.Data.SqlClient.SqlConnection(ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT StorageKey FROM dbo.Documents WHERE Id = {documentId}";
        var key = (string)command.ExecuteScalar()!;
        return Path.GetFullPath(Path.Combine(StorageRoot, key));
    }
}

[CollectionDefinition(Name)]
public sealed class ManualQueueTestGroup : ICollectionFixture<ManualQueueApiFactory>
{
    public const string Name = "api-manual-queue";
}

[Collection(ManualQueueTestGroup.Name)]
public sealed class DocumentQueueTests(ManualQueueApiFactory factory)
{
    private async Task<(TestApiClient Client, DocumentResponse Document)> UploadAsync(byte[] pdf)
    {
        var client = await factory.CreateStaffClientAsync();
        var request = await client.PostAsync("/api/v1/requests", new { description = $"Records {Guid.NewGuid():N}", receivedDate = "2027-01-15" });
        var requestId = (await request.Content.ReadFromJsonAsync<RequestResponse>(TestApiClient.Json))!.Id;

        var response = await client.PostFileAsync($"/api/v1/requests/{requestId}/documents", pdf);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (client, (await response.Content.ReadFromJsonAsync<DocumentResponse>(TestApiClient.Json))!);
    }

    private static Task<DocumentResponse> GetAsync(TestApiClient client, int id) =>
        client.GetJsonAsync<DocumentResponse>($"/api/v1/documents/{id}");

    [Fact]
    public async Task Text_is_unavailable_until_the_job_has_run()
    {
        await factory.DrainAsync();
        var (client, document) = await UploadAsync(TestPdfs.OneLine("Queued"));
        using var _ = client;
        document.Status.ShouldBe("Uploaded");

        var early = await client.GetAsync($"/api/v1/documents/{document.Id}/text");
        early.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await early.Content.ReadAsStringAsync()).ShouldContain("Text is not ready yet");

        (await factory.RunNextJobAsync()).ShouldBeTrue();

        (await GetAsync(client, document.Id)).Status.ShouldBe("ReadyForReview");
        (await client.GetJsonAsync<DocumentTextResponse>($"/api/v1/documents/{document.Id}/text")).Text.ShouldBe("Queued");
        (await factory.RunNextJobAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task An_unreadable_stored_file_fails_at_once_and_can_be_reprocessed_after_repair()
    {
        await factory.DrainAsync();
        var pdf = TestPdfs.OneLine("Repaired later");
        var (client, document) = await UploadAsync(pdf);
        using var _ = client;
        var path = factory.StoredPath(document.Id);
        await File.WriteAllBytesAsync(path, "%PDF-1.7\ncorrupted"u8.ToArray());

        await factory.RunNextJobAsync();

        var failed = await GetAsync(client, document.Id);
        failed.Status.ShouldBe("Failed");
        failed.FailureReason.ShouldBe(DocumentJobProcessor.UnreadableReason);
        var text = await client.GetAsync($"/api/v1/documents/{document.Id}/text");
        text.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await text.Content.ReadAsStringAsync()).ShouldContain("Processing failed");

        await File.WriteAllBytesAsync(path, pdf);
        var reprocess = await client.PostAsync($"/api/v1/documents/{document.Id}/reprocess");
        reprocess.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reprocess.Content.ReadFromJsonAsync<DocumentResponse>(TestApiClient.Json))!.Status.ShouldBe("Uploaded");

        await factory.RunNextJobAsync();

        (await GetAsync(client, document.Id)).Status.ShouldBe("ReadyForReview");
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var actions = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={document.Id}"))
            .Items.Select(e => e.Action).ToList();
        actions.ShouldContain("document.process_failed");
        actions.ShouldContain("document.reprocess");
        actions.ShouldContain("document.extract");
    }

    [Fact]
    public async Task A_missing_stored_file_fails_the_document_with_advice()
    {
        await factory.DrainAsync();
        var (client, document) = await UploadAsync(TestPdfs.OneLine("Lost"));
        using var _ = client;
        File.Delete(factory.StoredPath(document.Id));

        await factory.RunNextJobAsync();

        var failed = await GetAsync(client, document.Id);
        failed.Status.ShouldBe("Failed");
        failed.FailureReason!.ShouldContain("stored file is missing");
        (await client.GetAsync($"/api/v1/documents/{document.Id}/file")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Concurrent_workers_never_claim_the_same_job()
    {
        await factory.DrainAsync();
        var uploads = new List<TestApiClient>();
        var ids = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            var (client, document) = await UploadAsync(TestPdfs.OneLine($"Document {i}"));
            uploads.Add(client);
            ids.Add(document.Id);
        }

        var runs = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => factory.RunNextJobAsync()));

        runs.Count(ran => ran).ShouldBe(4);
        foreach (var id in ids)
        {
            (await GetAsync(uploads[0], id)).Status.ShouldBe("ReadyForReview");
        }
        uploads.ForEach(c => c.Dispose());
    }

    [Fact]
    public async Task A_job_whose_worker_died_is_claimed_again_after_its_lease()
    {
        await factory.DrainAsync();
        var (client, document) = await UploadAsync(TestPdfs.OneLine("Crash"));
        using var _ = client;

        // Simulate a worker that claimed the job and then died: running, with a lease already over.
        await factory.ExecuteSqlAsync(
            $"UPDATE dbo.ProcessingJobs SET Status = 'Running', Attempts = 1, LockedUntilUtc = DATEADD(minute, -1, SYSUTCDATETIME()) WHERE DocumentId = {document.Id}");

        (await factory.RunNextJobAsync()).ShouldBeTrue();

        (await GetAsync(client, document.Id)).Status.ShouldBe("ReadyForReview");
    }

    [Fact]
    public async Task Expired_documents_are_purged_with_their_file_and_audited()
    {
        await factory.DrainAsync();
        var (client, document) = await UploadAsync(TestPdfs.OneLine("Old"));
        using var _ = client;
        await factory.DrainAsync();
        var path = factory.StoredPath(document.Id);
        await factory.ExecuteSqlAsync($"UPDATE dbo.Documents SET PurgeAfterUtc = DATEADD(day, -1, SYSUTCDATETIME()) WHERE Id = {document.Id}");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<DocumentService>().PurgeExpiredAsync()).ShouldBe(1);
        }

        (await client.GetAsync($"/api/v1/documents/{document.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        File.Exists(path).ShouldBeFalse();
        using var supervisor = await factory.CreateSupervisorClientAsync();
        var purge = (await supervisor.GetJsonAsync<PagedResponse<AuditEventResponse>>($"/api/v1/audit?documentId={document.Id}"))
            .Items.Single(e => e.Action == "document.purge");
        purge.ActorRole.ShouldBe("System");
    }
}
