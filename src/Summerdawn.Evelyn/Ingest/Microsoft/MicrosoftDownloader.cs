using System.Text;
using System.Text.Json;

namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Downloads Microsoft Graph pages and persists each page to the run folder.
/// </summary>
public sealed class MicrosoftDownloader(HttpClient client)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Downloads the remaining pages for one Microsoft Graph export run.
    /// </summary>
    /// <param name="run">The persisted run metadata to continue.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public async Task DownloadAsync(MicrosoftRun run, CancellationToken cancellationToken = default)
    {
        string runJsonPath = Path.Combine(run.RunFolder, "run.json");
        await PersistRunAsync(run, runJsonPath, cancellationToken);

        string? requestUrl = run.NextLink;

        while (!string.IsNullOrWhiteSpace(requestUrl))
        {
            int nextPageNumber = run.LastCompletedPageNumber + 1;
            Console.WriteLine($"Downloading page {nextPageNumber}...");

            string responseJson = await SendRequestAsync(requestUrl, run.PageSize, cancellationToken);
            int itemCount = CountItems(responseJson);
            string? nextLink = ReadNextLink(responseJson);
            string pageTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
            string pageFilePath = Path.Combine(run.RunFolder, $"page-{nextPageNumber:D6}-{pageTimestamp}.json");

            await WriteTextAtomicallyAsync(pageFilePath, responseJson, cancellationToken);

            // Advance the durable run state only after the page payload is safely on disk.
            run.LastCompletedPageNumber = nextPageNumber;
            run.NextLink = nextLink;
            run.Status = nextLink is null ? "done" : "running";
            run.CompletedAtUtc = nextLink is null ? DateTimeOffset.UtcNow : null;

            await PersistRunAsync(run, runJsonPath, cancellationToken);

            Console.WriteLine($"Saved page {nextPageNumber} with {itemCount} item(s).");
            requestUrl = nextLink;
        }
    }

    private async Task<string> SendRequestAsync(string requestUrl, int pageSize, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        // Keep Graph object identifiers stable across reruns and follow-up processing.
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");

        using var response = await client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Microsoft Graph request failed with {(
                    int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null,
                response.StatusCode);
        }

        return content;
    }

    private static async Task PersistRunAsync(
        MicrosoftRun run,
        string runJsonPath,
        CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(run, JsonOptions);
        await WriteTextAtomicallyAsync(runJsonPath, json, cancellationToken);
    }

    private static async Task WriteTextAtomicallyAsync(
        string path,
        string content,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temporaryPath = $"{path}.tmp";
        await File.WriteAllTextAsync(temporaryPath, content, Encoding.UTF8, cancellationToken);
        File.Move(temporaryPath, path, overwrite: true);
    }

    private static string? ReadNextLink(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("@odata.nextLink", out var nextLinkElement)
            ? nextLinkElement.GetString()
            : null;
    }

    private static int CountItems(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("value", out var valueElement) ||
            valueElement.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        return valueElement.GetArrayLength();
    }
}
