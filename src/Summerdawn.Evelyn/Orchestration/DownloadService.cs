using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Runs Microsoft Graph and LinkedIn downloads from typed runtime parameters.
/// </summary>
public sealed class DownloadService(LinkedInRunFactory linkedInRunFactory, LinkedInDownloader linkedInDownloader, MicrosoftRunFactory microsoftRunFactory, MicrosoftDownloader microsoftDownloader)
{
    /// <summary>
    /// Downloads LinkedIn data.
    /// </summary>
    /// <param name="resource">The resource to download.</param>
    /// <param name="output">The export output root.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public Task DownloadLinkedInAsync(LinkedInDownloadResource resource, string? output = null, CancellationToken cancellationToken = default)
    {
        return linkedInDownloader.DownloadAsync(linkedInRunFactory.Create(resource, output), cancellationToken);
    }

    /// <summary>
    /// Continues a LinkedIn download from an existing run folder.
    /// </summary>
    /// <param name="continueFrom">An existing run folder to continue from.</param>
    /// <param name="cancellationToken">Cancels download resumption.</param>
    public async Task ResumeLinkedInAsync(string continueFrom, CancellationToken cancellationToken = default)
    {
        await linkedInDownloader.DownloadAsync(await linkedInRunFactory.ResumeAsync(continueFrom, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Downloads Microsoft Graph data.
    /// </summary>
    /// <param name="resource">The resource to download.</param>
    /// <param name="output">The export output root.</param>
    /// <param name="filter">The optional OData filter.</param>
    /// <param name="select">The optional select override.</param>
    /// <param name="start">The optional calendar start timestamp.</param>
    /// <param name="end">The optional calendar end timestamp.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public Task DownloadMicrosoftAsync(MicrosoftDownloadResource resource, string? output = null, string? filter = null, string? select = null, DateTimeOffset? start = null,
        DateTimeOffset? end = null, CancellationToken cancellationToken = default)
    {
        return microsoftDownloader.DownloadAsync(microsoftRunFactory.Create(resource, output, filter, select, start, end), cancellationToken);
    }

    /// <summary>
    /// Continues a Microsoft Graph download from an existing run folder.
    /// </summary>
    /// <param name="continueFrom">An existing run folder to continue from.</param>
    /// <param name="cancellationToken">Cancels download resumption.</param>
    public async Task ResumeMicrosoftAsync(string continueFrom, CancellationToken cancellationToken = default)
    {
        await microsoftDownloader.DownloadAsync(await microsoftRunFactory.ResumeAsync(continueFrom, cancellationToken), cancellationToken);
    }
}
