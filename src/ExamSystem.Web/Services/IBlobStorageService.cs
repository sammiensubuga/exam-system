namespace ExamSystem.Web.Services
{
    public interface IBlobStorageService
    {
        /// <summary>
        /// Uploads a file to the specified container and returns the blob's name
        /// (store this in your DB, e.g. in PaperPath or SnapshotPath).
        /// </summary>
        Task<string> UploadAsync(string containerName, string blobName, Stream content, string contentType);

        /// <summary>
        /// Generates a time-limited, authenticated download URL for a blob.
        /// Call this from your existing controller actions right before returning
        /// the file, so the link is only valid briefly and only for that request.
        /// </summary>
        Task<string> GetDownloadUrlAsync(string containerName, string blobName, TimeSpan validFor);

        /// <summary>
        /// Deletes a blob — useful if you ever need to clean up old snapshots/papers.
        /// </summary>
        Task DeleteAsync(string containerName, string blobName);
    }
}