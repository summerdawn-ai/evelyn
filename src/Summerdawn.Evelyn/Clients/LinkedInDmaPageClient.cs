using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Streams LinkedIn DMA pages with parsed paging metadata.
/// </summary>
/// <remarks>
/// <para>
/// The LinkedIn Member Data Portability API has several non-standard behaviors that this client
/// must preserve for correct pagination and resume behavior.
/// </para>
/// <list type="bullet">
///   <item>
///     <description>
///       <b><c>paging.count</c> and <c>paging.total</c> are not reliable item counts.</b>
///       <c>count</c> is a page-size hint echoed back by the API and does not necessarily match
///       the number of records in <c>snapshotData</c>. <c>total</c> does not map cleanly to pages
///       or items and should be treated as noise.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b><c>start</c> is a page cursor, not an item offset.</b> Values such as 0, 1, 2, and so on
///       identify whole pages, so callers should resume from the stored cursor exactly as returned.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Pagination follows only the <c>rel=next</c> link when present.</b> The client extracts the
///       next <c>start</c> value from <c>paging.links[].href</c> because computing the next cursor from
///       numeric fields alone is not reliable.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>Pages are fixed-size JSON blobs, not stable item batches.</b> Item counts vary with record size,
///       so callers must not infer completion from a short or full page.
///     </description>
///   </item>
///   <item>
///     <description>
///       <b>End of data is signaled by an error response.</b> LinkedIn commonly returns HTTP 404, and sometimes
///       HTTP 400 with <c>no data found</c>, when there are no additional pages.
///     </description>
///   </item>
/// </list>
/// </remarks>
public sealed class LinkedInDmaPageClient(HttpClient client)
{
    private const string BaseUrl = "https://api.linkedin.com/rest/memberSnapshotData";

    /// <summary>
    /// Streams LinkedIn pages for one resource, optionally resuming from a previously persisted cursor.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to fetch.</param>
    /// <param name="resumeFrom">The optional persisted page cursor to resume from. Defaults to the first page.</param>
    /// <param name="cancellationToken">Cancels the page stream.</param>
    public async IAsyncEnumerable<LinkedInPageResult> GetPagesAsync(LinkedInDownloadResource resource, int resumeFrom = 0,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Translate the Evelyn resource enum into the DMA domain string once per stream.
        string domain = GetDomain(resource);
        int currentStart = resumeFrom;

        while (true)
        {
            // Each LinkedIn start value is already a resumable page cursor, so the loop persists it verbatim.
            var result = await DownloadPageAsync(domain, currentStart, cancellationToken);
            yield return result;

            // Stop when LinkedIn signals completion or when the next cursor would not move us forward.
            if (result.IsDone || !result.NextStart.HasValue || result.NextStart.Value <= currentStart)
            {
                yield break;
            }

            currentStart = result.NextStart.Value;
        }
    }

    /// <summary>
    /// Maps one supported LinkedIn resource to the DMA domain value required by the API.
    /// </summary>
    private static string GetDomain(LinkedInDownloadResource resource) => resource switch
    {
        LinkedInDownloadResource.Inbox => "INBOX",
        _ => "CONNECTIONS",
    };

    /// <summary>
    /// Downloads one LinkedIn DMA page and normalizes LinkedIn's end-of-data behavior.
    /// </summary>
    private async Task<LinkedInPageResult> DownloadPageAsync(string domain, int start, CancellationToken cancellationToken)
    {
        string url = $"{BaseUrl}?q=criteria&domain={Uri.EscapeDataString(domain)}&start={start}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            // LinkedIn often uses an error response instead of an empty success page to signal that pagination is finished.
            if (IsEndOfDataError((int)response.StatusCode, content))
            {
                return new LinkedInPageResult
                {
                    Json = content,
                    ItemCount = 0,
                    NextStart = null,
                    IsDone = true,
                };
            }

            throw new HttpRequestException($"LinkedIn API request failed with {(int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null, response.StatusCode);
        }

        // Parse item count and cursor metadata from the same payload so callers can checkpoint after each successful import.
        var (itemCount, nextStart) = ParseResponse(content, start);
        return new LinkedInPageResult
        {
            Json = content,
            ItemCount = itemCount,
            NextStart = itemCount == 0 ? null : nextStart,
            IsDone = itemCount == 0,
        };
    }

    /// <summary>
    /// Determines whether a LinkedIn error response means there are no more pages.
    /// </summary>
    private static bool IsEndOfDataError(int statusCode, string body) =>
        statusCode == 404 ||
        (statusCode == 400 && body.Contains("no data found", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Extracts the current page item count and the next page cursor from one LinkedIn response payload.
    /// </summary>
    private static (int ItemCount, int NextStart) ParseResponse(string json, int currentStart)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        // LinkedIn nests the actual records under elements[0].snapshotData for the resources we import.
        int itemCount = 0;
        if (root.TryGetProperty("elements", out var elements) && elements.ValueKind == JsonValueKind.Array && elements.GetArrayLength() > 0)
        {
            var first = elements[0];
            if (first.TryGetProperty("snapshotData", out var snapshotData) && snapshotData.ValueKind == JsonValueKind.Array)
            {
                itemCount = snapshotData.GetArrayLength();
            }
        }

        // Fall back to a monotonically increasing cursor so callers still progress if the response omits a usable next link.
        int nextStart = currentStart + Math.Max(itemCount, 1);
        if (root.TryGetProperty("paging", out var paging))
        {
            if (paging.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Array)
            {
                // Prefer the explicit rel=next link because LinkedIn's numeric paging fields are not consistently reliable.
                foreach (var link in links.EnumerateArray())
                {
                    if (link.TryGetProperty("rel", out var rel) && rel.GetString() == "next" && link.TryGetProperty("href", out var href))
                    {
                        string? hrefStr = href.GetString();
                        if (hrefStr is not null)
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
                pagingStart.TryGetInt32(out int parsedStart) &&
                pagingCount.TryGetInt32(out int parsedCount) &&
                parsedStart + parsedCount > currentStart + itemCount)
            {
                // Keep the legacy numeric fallback for payloads that omit rel=next but still advance cleanly.
                nextStart = parsedStart + parsedCount;
            }
        }

        return (itemCount, nextStart);
    }
}
