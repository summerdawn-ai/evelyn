namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Runs LinkedIn downloads from typed runtime parameters.
/// </summary>
public sealed class LinkedInDownloadService(LinkedInRunFactory runFactory, LinkedInDownloader downloader)
{
    /// <summary>
    /// Downloads LinkedIn data.
    /// </summary>
    /// <param name="resource">
    /// The resource to download.
    /// </param>
    /// <param name="output">
    /// The export output root.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public Task DownloadAsync(
        LinkedInDownloadResource resource, string? output = null, CancellationToken cancellationToken = default)
    {
        return downloader.DownloadAsync(runFactory.Create(resource, output), cancellationToken);
    }

    /// <summary>
    /// Continues a LinkedIn download from an existing run folder.
    /// </summary>
    /// <param name="continueFrom">
    /// An existing run folder to continue from.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task ContinueAsync(string continueFrom, CancellationToken cancellationToken = default)
    {
        await downloader.DownloadAsync(
            await runFactory.ResumeAsync(continueFrom, cancellationToken),
            cancellationToken);
    }
}
