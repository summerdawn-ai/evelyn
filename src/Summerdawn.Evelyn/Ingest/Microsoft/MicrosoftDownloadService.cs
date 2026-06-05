namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Runs Microsoft Graph downloads from typed runtime parameters.
/// </summary>
public sealed class MicrosoftDownloadService(MicrosoftRunFactory runFactory, MicrosoftDownloader downloader)
{
    /// <summary>
    /// Downloads Microsoft Graph data.
    /// </summary>
    /// <param name="resource">
    /// The resource to download.
    /// </param>
    /// <param name="output">
    /// The export output root.
    /// </param>
    /// <param name="filter">
    /// The optional OData filter.
    /// </param>
    /// <param name="select">
    /// The optional select override.
    /// </param>
    /// <param name="start">
    /// The optional calendar start timestamp.
    /// </param>
    /// <param name="end">
    /// The optional calendar end timestamp.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public Task DownloadAsync(
        MicrosoftDownloadResource resource, string? output = null, string? filter = null, string? select = null,
        DateTimeOffset? start = null, DateTimeOffset? end = null, CancellationToken cancellationToken = default)
    {
        return downloader.DownloadAsync(
            runFactory.Create(resource, output, filter, select, start, end),
            cancellationToken);
    }

    /// <summary>
    /// Continues a Microsoft Graph download from an existing run folder.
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
