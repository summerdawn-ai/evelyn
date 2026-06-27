using System.Text;
using System.Text.Json;

namespace Summerdawn.Evelyn.Import;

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
    /// <param name="cancellationToken">Cancels the download.</param>
    public async Task DownloadAsync(MicrosoftRun run, CancellationToken cancellationToken = default)
    {
        string runJsonPath = Path.Combine(run.RunFolder, "run.json");
        await PersistRunAsync(run, runJsonPath, cancellationToken);

        while (true)
        {
            string? requestUrl = run.NextLink;
            while (!string.IsNullOrWhiteSpace(requestUrl))
            {
                int nextPageNumber = run.LastCompletedPageNumber + 1;
                Console.WriteLine($"Downloading page {nextPageNumber}...");

                string responseJson = await DownloadPageAsync(requestUrl, cancellationToken);
                int itemCount = CountItems(responseJson);
                string? nextLink = ReadNextLink(responseJson);
                string pageTimestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
                string pageFilePath = Path.Combine(run.RunFolder, $"page-{nextPageNumber:D6}-{pageTimestamp}.json");

                await WriteTextAtomicallyAsync(pageFilePath, responseJson, cancellationToken);

                // Advance the durable run state only after the page payload is safely on disk.
                run.LastCompletedPageNumber = nextPageNumber;
                run.NextLink = nextLink;
                run.Status = nextLink is null ? "done" : "running";
                run.CompletedAtUtc = nextLink is null ? DateTime.UtcNow : null;

                await PersistRunAsync(run, runJsonPath, cancellationToken);

                Console.WriteLine($"Saved page {nextPageNumber} with {itemCount} item(s).");
                requestUrl = nextLink;
            }

            if (!TryAdvanceCalendarSlice(run, out string? nextSliceUrl))
            {
                return;
            }

            run.NextLink = nextSliceUrl;
            run.Status = "running";
            run.CompletedAtUtc = null;
            await PersistRunAsync(run, runJsonPath, cancellationToken);
            Console.WriteLine($"Continuing calendar slice {run.CalendarSliceStartDateTime} to {run.CalendarSliceEndDateTime}...");
        }
    }

    internal static bool TryAdvanceCalendarSlice(MicrosoftRun run, out string? nextSliceUrl)
    {
        nextSliceUrl = null;

        if (!string.Equals(run.Resource, "calendar", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var overallStart = run.StartDateTime.TryParseAsUtc();
        var currentSliceStart = run.CalendarSliceStartDateTime.TryParseAsUtc();
        var currentSliceEnd = run.CalendarSliceEndDateTime.TryParseAsUtc();
        if (overallStart is null || currentSliceStart is null || currentSliceEnd is null)
        {
            return false;
        }

        if (currentSliceStart <= overallStart)
        {
            return false;
        }

        var nextSliceEnd = currentSliceStart.Value;
        var nextSliceStart = nextSliceEnd.AddDays(-1825);
        if (nextSliceStart < overallStart.Value)
        {
            nextSliceStart = overallStart.Value;
        }

        if (nextSliceStart >= nextSliceEnd)
        {
            return false;
        }

        run.CalendarSliceStartDateTime = nextSliceStart.ToUniversalTime().ToString("O");
        run.CalendarSliceEndDateTime = nextSliceEnd.ToUniversalTime().ToString("O");
        nextSliceUrl = MicrosoftRunFactory.BuildMicrosoftUrl(
            run.UserId,
            run.Resource,
            run.EndpointSegment,
            run.Select,
            run.Filter,
            run.CalendarSliceStartDateTime,
            run.CalendarSliceEndDateTime,
            run.PageSize);
        return true;
    }

    /// <summary>
    /// Downloads one Microsoft Graph page and returns the raw response JSON.
    /// </summary>
    internal async Task<string> DownloadPageAsync(string requestUrl, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        // Keep Graph object identifiers stable across reruns and follow-up processing.
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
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

    private static async Task PersistRunAsync(MicrosoftRun run, string runJsonPath, CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(run, JsonOptions);
        await WriteTextAtomicallyAsync(runJsonPath, json, cancellationToken);
    }

    private static async Task WriteTextAtomicallyAsync(string path, string content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temporaryPath = $"{path}.tmp";
        await File.WriteAllTextAsync(temporaryPath, content, Encoding.UTF8, cancellationToken);
        File.Move(temporaryPath, path, overwrite: true);
    }

    internal static string? ReadNextLink(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("@odata.nextLink", out var nextLinkElement)
            ? nextLinkElement.GetString()
            : null;
    }

    internal static int CountItems(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("value", out var valueElement) || valueElement.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        return valueElement.GetArrayLength();
    }
}
