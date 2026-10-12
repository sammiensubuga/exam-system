using System.Collections.Concurrent;

using ExamSystem.Web.Services;

namespace ExamSystem.IntegrationTests.Infrastructure;

// Replaces AzureBlobStorageService in the test host. Files live in a dictionary for the
// lifetime of one test class, so no test can reach Azure or the internet.
public class InMemoryBlobStorage : IBlobStorageService
{
    public ConcurrentDictionary<(string Container, string Name), (byte[] Bytes, string ContentType)> Blobs { get; } = new();

    public async Task<string> UploadAsync(string containerName, string blobName, Stream content, string contentType)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        Blobs[(containerName, blobName)] = (buffer.ToArray(), contentType);
        return blobName;
    }

    // Mirrors the real service: a missing blob is a FileNotFoundException, and the "SAS" URL
    // points at a host that can never resolve, so a test that followed it would fail loudly.
    public Task<string> GetDownloadUrlAsync(string containerName, string blobName, TimeSpan validFor)
    {
        if (!Blobs.ContainsKey((containerName, blobName)))
        {
            throw new FileNotFoundException($"Blob '{blobName}' not found in container '{containerName}'.");
        }

        return Task.FromResult($"https://blob.invalid/{containerName}/{blobName}");
    }

    public Task DeleteAsync(string containerName, string blobName)
    {
        Blobs.TryRemove((containerName, blobName), out _);
        return Task.CompletedTask;
    }
}
