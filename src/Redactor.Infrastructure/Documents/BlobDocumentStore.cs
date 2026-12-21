using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Redactor.Application.Documents;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// Production storage in one private Blob container. The client authenticates with a managed identity
/// (see <see cref="DependencyInjection"/>); there is no account key. A lifecycle rule on the container
/// deletes blobs after the retention period as a backstop to the app's own purge (S12).
/// </summary>
public sealed class BlobDocumentStore(BlobContainerClient container) : IDocumentStore
{
    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        var blob = container.GetBlobClient(key);
        await blob.UploadAsync(
            content,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = "application/pdf" },
                // Never overwrite: keys are unique, so an existing blob means something is wrong.
                Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            },
            cancellationToken);
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            return await container.GetBlobClient(key).OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new FileNotFoundException("The stored document is missing.", key, ex);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
        await container.GetBlobClient(key).DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);
}
