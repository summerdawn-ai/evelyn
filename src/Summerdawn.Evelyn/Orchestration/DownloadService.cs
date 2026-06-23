using Summerdawn.Evelyn.Import;

using LRunFactory = Summerdawn.Evelyn.Import.LinkedInRunFactory;
using MRunFactory = Summerdawn.Evelyn.Import.MicrosoftRunFactory;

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
    /// Resumes the latest LinkedIn download run for one resource.
    /// </summary>
    public async Task ResumeLinkedInAsync(LinkedInDownloadResource resource, string? output = null, string? runName = null, CancellationToken cancellationToken = default)
    {
        string runFolder = FindRunFolder(liFactory.GetResourceRoots(resource, output), runName);
        var run = await liFactory.ResumeAsync(runFolder, cancellationToken);
        await ResumeDownloadAsync(run, cancellationToken, liDownloader.DownloadAsync);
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
    /// Resumes the latest Microsoft download run for one resource.
    /// </summary>
    public async Task ResumeMicrosoftAsync(MicrosoftDownloadResource resource, string? output = null, string? runName = null, CancellationToken cancellationToken = default)
    {
        string runFolder = FindRunFolder(msFactory.GetResourceRoots(resource, output), runName);
        var run = await msFactory.ResumeAsync(runFolder, cancellationToken);
        await ResumeDownloadAsync(run, cancellationToken, msDownloader.DownloadAsync);
    }

    /// <summary>
    /// Downloads Microsoft Graph data incrementally from the latest completed run for one resource.
    /// </summary>
    /// <param name="resource">The resource to download incrementally.</param>
    /// <param name="output">The optional export root to search.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public async Task DownloadMicrosoftIncrementalAsync(MicrosoftDownloadResource resource, string? output = null, CancellationToken cancellationToken = default)
    {
        string[] resourceRoots = msFactory.GetResourceRoots(resource, output);
        string runFolder = await FindLatestCompletedRunFolderAsync(resourceRoots, cancellationToken);
        var sourceRun = await msFactory.ResumeAsync(runFolder, cancellationToken);

        var run = msFactory.CreateIncremental(sourceRun);
        await DownloadAsync(run, cancellationToken, msDownloader.DownloadAsync);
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

    private static string FindRunFolder(IEnumerable<string> resourceRoots, string? runName)
    {
        if (runName is null)
        {
            return FindLatestRunFolder(resourceRoots);
        }

        string[] runFolders = resourceRoots
            .Where(Directory.Exists)
            .SelectMany(root => Directory.GetDirectories(root)
                .Where(path => string.Equals(Path.GetFileName(path), runName, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        if (runFolders.Length == 0)
        {
            throw new InvalidOperationException($"No run folder named '{runName}' was found under the configured export roots.");
        }

        return runFolders.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).Last();
    }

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

    private async Task<string> FindLatestCompletedRunFolderAsync(IEnumerable<string> resourceRoots, CancellationToken cancellationToken)
    {
        string[] runFolders = resourceRoots
            .Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories)
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (string runFolder in runFolders)
        {
            var run = await msFactory.ResumeAsync(runFolder, cancellationToken);
            if (IsComplete(run))
            {
                return runFolder;
            }
        }

        throw new InvalidOperationException("No completed Microsoft runs were found under the configured export roots.");
    }

}
