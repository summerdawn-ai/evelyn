using System.Text.Json;

using Microsoft.Extensions.Configuration;

namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Creates and resumes LinkedIn download runs.
/// </summary>
public sealed class LinkedInRunFactory(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Creates a new LinkedIn download run.
    /// </summary>
    /// <param name="resource">
    /// The resource to download.
    /// </param>
    /// <param name="output">
    /// The export output root.
    /// </param>
    public LinkedInRun Create(LinkedInDownloadResource resource, string? output = null)
    {
        string userId = GetUserId();
        var resourceDefinition = GetResourceDefinition(resource);
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output ?? @".\export\linkedin");
        string resourceRoot = Path.Combine(outputRoot, IngestPaths.SanitizePathSegment(userId),
            resourceDefinition.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);

        Directory.CreateDirectory(runFolder);

        return new LinkedInRun
        {
            Status = "running",
            Resource = resourceDefinition.ManifestName,
            Domain = resourceDefinition.Domain,
            UserId = userId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            NextStart = 0,
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = null,
        };
    }

    /// <summary>
    /// Resumes a LinkedIn run from an existing run folder.
    /// </summary>
    /// <param name="continueFrom">
    /// The existing run folder.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task<LinkedInRun> ResumeAsync(string continueFrom, CancellationToken cancellationToken = default)
    {
        string sourceRunFolder = Path.GetFullPath(continueFrom);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");
        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<LinkedInRun>(json, CamelCaseJsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new LinkedInRun
        {
            Status = "running",
            Resource = sourceRun.Resource,
            Domain = sourceRun.Domain,
            UserId = sourceRun.UserId,
            OutputRoot = sourceRun.OutputRoot,
            ResourceRoot = sourceRun.ResourceRoot,
            RunFolder = runFolder,
            NextStart = sourceRun.NextStart,
            LastCompletedPageNumber = sourceRun.LastCompletedPageNumber,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = sourceRunFolder,
        };
    }

    private string GetUserId()
    {
        var section = configuration.GetSection("LinkedIn");
        return section["UserId"]!;
    }

    private static LinkedInResourceDefinition GetResourceDefinition(LinkedInDownloadResource resource) =>
        resource switch
        {
            LinkedInDownloadResource.Inbox => new LinkedInResourceDefinition("Inbox", "INBOX"),
            _ => new LinkedInResourceDefinition("Connections", "CONNECTIONS"),
        };

    private sealed record LinkedInResourceDefinition(string ManifestName, string Domain);
}
