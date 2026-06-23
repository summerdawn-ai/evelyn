using LRunFactory = Summerdawn.Evelyn.Import.LinkedInRunFactory;
using MRunFactory = Summerdawn.Evelyn.Import.MicrosoftRunFactory;
using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Runs Microsoft Graph and LinkedIn downloads from typed runtime parameters.
/// </summary>
public sealed class DownloadService(LRunFactory liFactory, LinkedInDownloader liDownloader, MRunFactory msFactory, MicrosoftDownloader msDownloader)
{
    /// <summary>
    /// Downloads LinkedIn data.
    /// </summary>
    /// <param name="resource">The resource to download.</param>
    /// <param name="output">The export output root.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public Task DownloadLinkedInAsync(LinkedInDownloadResource resource, string? output = null, CancellationToken cancellationToken = default)
    {
        var run = liFactory.Create(resource, output);
        return DownloadAsync(run, cancellationToken, liDownloader.DownloadAsync);
    }

    /// <summary>
    /// Continues a LinkedIn download from an existing run folder.
    /// </summary>
    /// <param name="runFolder">An existing run folder to resume.</param>
    /// <param name="cancellationToken">Cancels download resumption.</param>
    public async Task ResumeLinkedInAsync(string runFolder, CancellationToken cancellationToken = default) =>
        await ResumeDownloadAsync(await liFactory.ResumeAsync(runFolder, cancellationToken), cancellationToken, liDownloader.DownloadAsync);

    /// <summary>
    /// Resumes the latest LinkedIn download run for one resource.
    /// </summary>
    public async Task ResumeLinkedInAsync(LinkedInDownloadResource resource, CancellationToken cancellationToken = default)
    {
        await ResumeLinkedInAsync(FindLatestRunFolder(liFactory.GetResourceRoots(resource)), cancellationToken);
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
    public Task DownloadMicrosoftAsync(
        MicrosoftDownloadResource resource,
        string? output = null,
        string? filter = null,
        string? select = null,
        DateTimeOffset? start = null,
        DateTimeOffset? end = null,
        CancellationToken cancellationToken = default)
    {
        var run = msFactory.Create(resource, output, filter, select, start, end);
        return DownloadAsync(run, cancellationToken, msDownloader.DownloadAsync);
    }

    /// <summary>
    /// Continues a Microsoft Graph download from an existing run folder.
    /// </summary>
    /// <param name="runFolder">An existing run folder to resume.</param>
    /// <param name="cancellationToken">Cancels download resumption.</param>
    public async Task ResumeMicrosoftAsync(string runFolder, CancellationToken cancellationToken = default) =>
        await ResumeDownloadAsync(await msFactory.ResumeAsync(runFolder, cancellationToken), cancellationToken, msDownloader.DownloadAsync);

    /// <summary>
    /// Resumes the latest Microsoft download run for one resource.
    /// </summary>
    public async Task ResumeMicrosoftAsync(MicrosoftDownloadResource resource, CancellationToken cancellationToken = default)
    {
        await ResumeMicrosoftAsync(FindLatestRunFolder(msFactory.GetResourceRoots(resource)), cancellationToken);
    }

    private static async Task DownloadAsync<TRun>(TRun run, CancellationToken cancellationToken, Func<TRun, CancellationToken, Task> downloadAsync)
        where TRun : class
    {
        string runFolder = GetRunFolder(run);
        Console.WriteLine($"Initializing download to {runFolder}...");

        await downloadAsync(run, cancellationToken);

        Console.WriteLine($"Download finished: {runFolder}");
    }

    private static async Task ResumeDownloadAsync<TRun>(TRun run, CancellationToken cancellationToken, Func<TRun, CancellationToken, Task> downloadAsync)
        where TRun : class
    {
        string runFolder = GetRunFolder(run);
        Console.WriteLine($"Resuming download at {runFolder}...");

        if (IsComplete(run))
        {
            Console.WriteLine("Run already complete.");
            return;
        }

        await downloadAsync(run, cancellationToken);

        Console.WriteLine($"Download finished: {runFolder}");
    }

    private static string GetRunFolder(object run) =>
        run switch
        {
            MicrosoftRun microsoftRun => microsoftRun.RunFolder,
            LinkedInRun linkedInRun => linkedInRun.RunFolder,
            _ => throw new InvalidOperationException($"Unsupported download run type: {run.GetType().FullName}"),
        };

    private static bool IsComplete(object run) =>
        run switch
        {
            MicrosoftRun microsoftRun => string.Equals(microsoftRun.Status, "done", StringComparison.OrdinalIgnoreCase),
            LinkedInRun linkedInRun => string.Equals(linkedInRun.Status, "done", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    private static string FindLatestRunFolder(IEnumerable<string> resourceRoots)
    {
        string[] runFolders = resourceRoots
            .Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories)
            .ToArray();

        if (runFolders.Length == 0)
        {
            throw new InvalidOperationException("No runs found under the configured export roots.");
        }

        return runFolders.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).Last();
    }

}
