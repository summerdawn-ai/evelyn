using System.Text.Json;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Creates and resumes LinkedIn download runs.
/// </summary>
public sealed class LinkedInRunFactory(IOptions<LinkedInConnectorOptions> options)
{
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Creates a new LinkedIn download run.
    /// </summary>
    /// <param name="resource">The resource to download.</param>
    /// <param name="output">The export output root.</param>
    public LinkedInRun Create(LinkedInDownloadResource resource, string? output = null)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output ?? @".\export\linkedin");
        string resourceRoot = Path.Combine(outputRoot, "LinkedIn", ImportPaths.SanitizePathSegment(userId), resourceDefinition.ManifestName);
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
        };
    }

    /// <summary>
    /// Resumes a LinkedIn run from an existing run folder.
    /// </summary>
    /// <param name="runFolder">The existing run folder.</param>
    /// <param name="cancellationToken">Cancels run restoration.</param>
    public async Task<LinkedInRun> ResumeAsync(string runFolder, CancellationToken cancellationToken = default)
    {
        string sourceRunFolder = Path.GetFullPath(runFolder);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");
        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<LinkedInRun>(json, CamelCaseJsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        return sourceRun;
    }

    public string[] GetResourceRoots(LinkedInDownloadResource resource) =>
        GetResourceRoots(resource, null);

    public string[] GetResourceRoots(LinkedInDownloadResource resource, string? output)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:LinkedIn:UserId' configuration.");
        string outputRoot = Path.GetFullPath(output ?? @".\export\linkedin");
        string userSegment = ImportPaths.SanitizePathSegment(userId);
        string resourceSegment = resource.ToString().ToLowerInvariant();

        return [
            Path.Combine(outputRoot, "LinkedIn", userSegment, resourceSegment),
            Path.Combine(outputRoot, userSegment, resourceSegment),
        ];
    }

    private static LinkedInResourceDefinition GetResourceDefinition(LinkedInDownloadResource resource) =>
        resource switch
        {
            LinkedInDownloadResource.Inbox => new LinkedInResourceDefinition("inbox", "INBOX"),
            _ => new LinkedInResourceDefinition("connections", "CONNECTIONS"),
        };

    private sealed record LinkedInResourceDefinition(string ManifestName, string Domain);
}
