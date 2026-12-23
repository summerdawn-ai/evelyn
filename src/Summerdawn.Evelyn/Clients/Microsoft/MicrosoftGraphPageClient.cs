using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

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
    public async IAsyncEnumerable<MicrosoftPageResult> GetPagesAsync(MicrosoftResource resource, string userId, string? filter = null, string? select = null,
        string? startDateTime = null, string? endDateTime = null, int pageSize = 200,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var continuationToken = MicrosoftGraphContinuationToken.Create(userId, resource, filter, select, startDateTime, endDateTime, pageSize);
        logger.LogDebug("Starting Microsoft Graph paging for {Resource}.", resource);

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

        while (!token.IsDone)
        {
            // Download the current page first so item counting and cursor extraction stay tied to the same payload.
            string responseJson = await DownloadPageAsync(token.RequestUrl, cancellationToken);
            int itemCount = CountItems(responseJson);
            string? graphNextLink = ReadNextLink(responseJson);
            token = token.Advance(graphNextLink);
            logger.LogDebug("Received a Microsoft Graph page with {ItemCount} item(s).", itemCount);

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
        // Immutable ids keep imported source ids stable across repeated exports.
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Gone && IsInvalidCursor(content))
            {
                throw new InvalidCursorException(response.StatusCode);
            }

            // Include the raw body so callers can persist the provider error payload for diagnosis.
            throw new HttpRequestException($"Microsoft Graph request failed with {(int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null, response.StatusCode);
        }

        return content;
    }

    internal sealed class InvalidCursorException(HttpStatusCode status) : HttpRequestException("Microsoft Graph rejected the page token.", null, status);

    /// <summary>
    /// Recognizes explicit paging errors without treating a generic bad request as a reason to replay the import.
    /// </summary>
    private static bool IsInvalidCursor(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var error = document.RootElement;
            string property = "error";
            while (error.ValueKind == JsonValueKind.Object && error.TryGetProperty(property, out error))
            {
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String &&
                    code.GetString() is "InvalidSkipToken" or "ErrorInvalidSkipToken" or "DirectoryPageTokenNotFoundException" or "SyncStateNotFound")
                {
                    return true;
                }

                property = "innerError";
            }
        }
        catch (JsonException)
        {
            // An unrecognized response is not proof that the cursor expired.
        }

        return false;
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
