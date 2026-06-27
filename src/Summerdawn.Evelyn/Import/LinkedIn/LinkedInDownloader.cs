using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Downloads LinkedIn member snapshot data (connections, inbox messages) using the Member Data Portability API.
/// </summary>
/// <remarks>
/// <para>
/// The LinkedIn Member Data Portability API has several non-standard behaviours that the downloader
/// works around:
/// </para>
/// <list type="bullet">
///   <item>
///     <description>
///       <b>paging.count and paging.total are meaningless.</b> <c>count</c> is a page-size hint echoed back
///       verbatim; it bears no relation to the number of items in <c>snapshotData</c>. <c>total</c> does not
///       correspond to pages, items, or anything observable — treat both as noise.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>start is a page index, not an item offset.</b> The values 0, 1, 2 … identify whole pages.
///       Do not multiply <c>start</c> by <c>count</c>.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Pagination follows rel=next links exclusively.</b> Extract the <c>start=N</c> parameter from
///       <c>paging.links[rel=next].href</c> and use that for the next request. There is no reliable way to
///       compute the next start value from numeric fields alone.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Pages are fixed-size (~802 KB) JSON blobs.</b> LinkedIn stores snapshot data as pre-built files
///       of a fixed byte size; item counts per page vary depending on individual item sizes. You cannot infer
///       whether you are on the last page from the item count.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>End of data is signalled by a 404 (sometimes a 400 with "no data found").</b> Keep following
///       <c>rel=next</c> links until a non-success status is received, then pagination is complete.
///     </description>
///   </item>
/// </list>
/// </remarks>
public sealed class LinkedInDownloader(HttpClient client)
{
    private const string BaseUrl = "https://api.linkedin.com/rest/memberSnapshotData";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>
    /// Downloads the remaining pages for one LinkedIn export run.
    /// </summary>
    /// <param name="run">The persisted run metadata to continue.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    public async Task DownloadAsync(LinkedInRun run, CancellationToken cancellationToken = default)
    {
        string runJsonPath = Path.Combine(run.RunFolder, "run.json");
        await PersistRunAsync(run, runJsonPath, cancellationToken);

        int? nextStart = run.NextStart;

        while (nextStart.HasValue)
        {
            int currentStart = nextStart.Value;
            int nextPageNumber = run.LastCompletedPageNumber + 1;
            Console.WriteLine($"Downloading page {nextPageNumber} (start={currentStart})...");

            var (responseJson, isDone, itemCount, computedNextStart) =
                await DownloadPageAsync(run.Domain, currentStart, cancellationToken);

            string pageTimestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
            string pageFilePath = Path.Combine(run.RunFolder, $"page-{nextPageNumber:D6}-{pageTimestamp}.json");

            await WriteTextAtomicallyAsync(pageFilePath, responseJson, cancellationToken);

            run.LastCompletedPageNumber = nextPageNumber;
            run.NextStart = isDone ? null : computedNextStart;
            run.Status = isDone ? "done" : "running";
            run.CompletedAtUtc = isDone ? DateTime.UtcNow : null;

            await PersistRunAsync(run, runJsonPath, cancellationToken);

            Console.WriteLine($"Saved page {nextPageNumber} with {itemCount} item(s).");
            nextStart = run.NextStart;
        }

        Console.WriteLine($"Run complete. Pages: {run.LastCompletedPageNumber}, status: {run.Status}");
    }

    /// <summary>
    /// Downloads one LinkedIn member snapshot page and returns page data plus paging state.
    /// </summary>
    internal async Task<(string Json, bool IsDone, int ItemCount, int? NextStart)> DownloadPageAsync(string domain, int start, CancellationToken cancellationToken = default)
    {
        string url = $"{BaseUrl}?q=criteria&domain={Uri.EscapeDataString(domain)}&start={start}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            if (IsEndOfDataError((int)response.StatusCode, content))
            {
                return (content, true, 0, null);
            }

            throw new HttpRequestException(
                $"LinkedIn API request failed with {(
                    int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null,
                response.StatusCode);
        }

        var (itemCount, nextStart) = ParseResponse(content, start);
        return (content, itemCount == 0, itemCount, nextStart);
    }

    // LinkedIn uses 404 (sometimes with "no data found", sometimes not) to signal end of data.
    private static bool IsEndOfDataError(int statusCode, string body) =>
        statusCode == 404 ||
        (statusCode == 400 && body.Contains("no data found", StringComparison.OrdinalIgnoreCase));

    private static (int itemCount, int nextStart) ParseResponse(string json, int currentStart)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        int itemCount = 0;

        if (root.TryGetProperty("elements", out var elements) && elements.ValueKind == JsonValueKind.Array && elements.GetArrayLength() > 0)
        {
            var first = elements[0];
            if (first.TryGetProperty("snapshotData", out var snapshotData) && snapshotData.ValueKind == JsonValueKind.Array)
            {
                itemCount = snapshotData.GetArrayLength();
            }
        }

        // Default: advance by actual item count so we don't re-request already-fetched offsets.
        int nextStart = currentStart + Math.Max(itemCount, 1);

        if (root.TryGetProperty("paging", out var paging))
        {
            // Prefer the next link href: LinkedIn's paging.count is a page-size hint,
            // not the number of items actually returned in snapshotData.
            if (paging.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Array)
            {
                foreach (var link in links.EnumerateArray())
                {
                    if (link.TryGetProperty("rel", out var rel) && rel.GetString() == "next" && link.TryGetProperty("href", out var href))
                    {
                        string? hrefStr = href.GetString();
                        if (hrefStr != null)
                        {
                            var match = Regex.Match(hrefStr, @"[?&]start=(\d+)");
                            if (match.Success && int.TryParse(match.Groups[1].Value, out int parsed))
                            {
                                nextStart = parsed;
                            }
                        }

                        break;
                    }
                }
            }
            else if (paging.TryGetProperty("start", out var pagingStart) &&
                     paging.TryGetProperty("count", out var pagingCount) &&
                     pagingStart.TryGetInt32(out int s) &&
                     pagingCount.TryGetInt32(out int c) &&
                     s + c > currentStart + itemCount)
            {
                // Only trust start+count when it advances further than our item count would.
                nextStart = s + c;
            }
        }

        return (itemCount, nextStart);
    }

    private static async Task PersistRunAsync(LinkedInRun run, string runJsonPath, CancellationToken cancellationToken)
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
}
