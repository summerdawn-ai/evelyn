using System.Runtime.CompilerServices;
using System.Text.Json;

using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Streams Microsoft Graph pages with continuation-token paging.
/// </summary>
public sealed class MicrosoftGraphPageClient(HttpClient client, ILogger<MicrosoftGraphPageClient> logger)
{
    /// <summary>
    /// Streams Microsoft Graph pages starting from a fresh resource request.
    /// </summary>
    /// <param name="resource">The Microsoft resource to download.</param>
    /// <param name="userId">The Microsoft Graph user identifier to query.</param>
    /// <param name="filter">The optional OData filter to apply.</param>
    /// <param name="select">The optional select clause to apply.</param>
    /// <param name="startDateTime">The optional overall calendar range start.</param>
    /// <param name="endDateTime">The optional overall calendar range end.</param>
    /// <param name="pageSize">The requested Microsoft Graph page size.</param>
    /// <param name="cancellationToken">Cancels the page stream.</param>
    public async IAsyncEnumerable<MicrosoftPageResult> GetPagesAsync(MicrosoftDownloadResource resource, string userId, string? filter = null, string? select = null,
        string? startDateTime = null, string? endDateTime = null, int pageSize = 200,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var continuationToken = MicrosoftGraphContinuationToken.Create(userId, resource, filter, select, startDateTime, endDateTime, pageSize);
        logger.LogDebug("Starting Microsoft Graph paging for {Resource} at {RequestUrl}.", resource, continuationToken.RequestUrl);

        await foreach (var page in GetPagesAsync(continuationToken.ToString(), cancellationToken))
        {
            yield return page;
        }
    }

    /// <summary>
    /// Streams Microsoft Graph pages starting from a persisted continuation token.
    /// </summary>
    /// <param name="continuationToken">The continuation token returned by a previous Microsoft page result.</param>
    /// <param name="cancellationToken">Cancels the page stream.</param>
    public async IAsyncEnumerable<MicrosoftPageResult> GetPagesAsync(string continuationToken,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var token = MicrosoftGraphContinuationToken.Parse(continuationToken);
        logger.LogDebug("Resuming Microsoft Graph paging from {RequestUrl}.", token.RequestUrl);

        while (!token.IsDone)
        {
            string requestUrl = token.RequestUrl;
            // Download the current page first so item counting and cursor extraction stay tied to the same payload.
            string responseJson = await DownloadPageAsync(requestUrl, cancellationToken);
            int itemCount = CountItems(responseJson);
            string? graphNextLink = ReadNextLink(responseJson);
            logger.LogDebug("Microsoft Graph page from {RequestUrl} returned {ItemCount} item(s) and nextLink={HasNextLink}.",
                requestUrl, itemCount, !string.IsNullOrWhiteSpace(graphNextLink));

            string previousRequestUrl = token.RequestUrl;
            token = token.Advance(graphNextLink);
            logger.LogDebug("Advanced Microsoft Graph token from {PreviousRequestUrl} to {NextRequestUrl}; done={IsDone}.",
                previousRequestUrl, token.RequestUrl, token.IsDone);

            // Expose the provider page plus the normalized continuation token that direct-import workers persist.
            yield return new MicrosoftPageResult
            {
                Json = responseJson,
                ItemCount = itemCount,
                ContinuationToken = token.IsDone ? null : token.ToString(),
                IsDone = token.IsDone,
            };
        }
    }

    /// <summary>
    /// Downloads one Microsoft Graph page and throws with the response body when Graph returns an error.
    /// </summary>
    private async Task<string> DownloadPageAsync(string requestUrl, CancellationToken cancellationToken)
    {
        logger.LogDebug("Requesting Microsoft Graph page URL {RequestUrl}.", requestUrl);

        // Immutable ids keep imported source ids stable across repeated exports.
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            // Include the raw body so callers can persist the provider error payload for diagnosis.
            throw new HttpRequestException($"Microsoft Graph request failed with {(int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null, response.StatusCode);
        }

        return content;
    }

    /// <summary>
    /// Reads the raw Graph next-link value from one response payload.
    /// </summary>
    private static string? ReadNextLink(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("@odata.nextLink", out var nextLinkElement)
            ? nextLinkElement.GetString()
            : null;
    }

    /// <summary>
    /// Counts the number of source items contained in one Graph response payload.
    /// </summary>
    private static int CountItems(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("value", out var valueElement) || valueElement.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        return valueElement.GetArrayLength();
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);
}
