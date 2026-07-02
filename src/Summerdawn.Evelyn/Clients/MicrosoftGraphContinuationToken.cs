using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents one Microsoft Graph pagination token, including calendar slice metadata and terminal state.
/// </summary>
/// <remarks>
/// Microsoft Graph calendar exports do not advance through one simple next-link chain. They page within a bounded
/// calendarView window first and then move to the next older slice, so the continuation token must carry both the
/// request URL and the slice bounds needed to resume exactly where the previous page stream stopped.
/// </remarks>
internal sealed class MicrosoftGraphContinuationToken
{
    // Graph calendar exports can only request a bounded window at a time, so slice boundaries are capped.
    private const int MaxCalendarSpanDays = 1825;

    private MicrosoftGraphContinuationToken(string requestUrl, string? overallStartDateTime, string? overallEndDateTime, string? sliceStartDateTime,
        string? sliceEndDateTime, bool isDone)
    {
        RequestUrl = requestUrl;
        OverallStartDateTime = overallStartDateTime;
        OverallEndDateTime = overallEndDateTime;
        SliceStartDateTime = sliceStartDateTime;
        SliceEndDateTime = sliceEndDateTime;
        IsDone = isDone;
    }

    /// <summary>
    /// Gets the request URL encoded in the token.
    /// </summary>
    // The request URL is the active provider cursor, whether it is a first request, a nextLink, or the start of a new slice.
    public string RequestUrl { get; }

    /// <summary>
    /// Gets the overall calendar range start when the token represents a calendar export.
    /// </summary>
    public string? OverallStartDateTime { get; }

    /// <summary>
    /// Gets the overall calendar range end when the token represents a calendar export.
    /// </summary>
    public string? OverallEndDateTime { get; }

    /// <summary>
    /// Gets the current calendar slice start when the token represents a calendar export.
    /// </summary>
    public string? SliceStartDateTime { get; }

    /// <summary>
    /// Gets the current calendar slice end when the token represents a calendar export.
    /// </summary>
    public string? SliceEndDateTime { get; }

    /// <summary>
    /// Gets whether the token contains calendar slice metadata.
    /// </summary>
    // Calendar tokens need extra state because the provider cursor alone is not enough to resume a bounded window export.
    public bool IsCalendar => OverallStartDateTime is not null;

    /// <summary>
    /// Gets whether the current token is the terminal page state.
    /// </summary>
    public bool IsDone { get; }

    /// <summary>
    /// Creates the initial continuation token for one Microsoft Graph request.
    /// </summary>
    public static MicrosoftGraphContinuationToken Create(string userId, MicrosoftDownloadResource resource, string? filter, string? select,
        string? startDateTime, string? endDateTime, int pageSize)
    {
        // Resolve the effective request shape once so both fresh runs and resumed runs share the same token format.
        var definition = GetResourceDefinition(resource);
        string effectiveSelect = string.IsNullOrWhiteSpace(select) ? definition.DefaultSelect : select;
        string? requestStart = startDateTime;
        string? requestEnd = endDateTime;

        if (resource == MicrosoftDownloadResource.Calendar)
        {
            // Calendar exports must start from one bounded slice because Graph paginates inside each slice before moving to older ranges.
            var overallStart = startDateTime.TryParseAsUtc();
            var overallEnd = endDateTime.TryParseAsUtc();
            if (overallStart is null || overallEnd is null)
            {
                throw new InvalidOperationException("Calendar exports require both start and end timestamps.");
            }

            // Start from the newest slice so resumable imports make forward progress toward the present first.
            (var sliceStart, var sliceEnd) = GetInitialCalendarSlice(overallStart.Value, overallEnd.Value);
            requestStart = sliceStart.ToUniversalTime().ToString("O");
            requestEnd = sliceEnd.ToUniversalTime().ToString("O");
        }

        // Build the provider URL once, then wrap it in a token that can later carry calendar-specific metadata.
        string requestUrl = BuildMicrosoftUrl(userId, definition.ManifestName, definition.EndpointSegment, effectiveSelect, filter, requestStart, requestEnd, pageSize);

        // Non-calendar resources can resume directly from the request URL, while calendar resources need slice metadata appended.
        return resource == MicrosoftDownloadResource.Calendar
            ? new MicrosoftGraphContinuationToken(requestUrl, startDateTime!, endDateTime!, requestStart!, requestEnd!, false)
            : new MicrosoftGraphContinuationToken(requestUrl, null, null, null, null, false);
    }

    /// <summary>
    /// Parses one persisted continuation token string.
    /// </summary>
    public static MicrosoftGraphContinuationToken Parse(string continuationToken)
    {
        // Most tokens are plain URLs, so short-circuit unless the token includes the calendar metadata suffix.
        if (!IsCalendarContinuationToken(continuationToken))
        {
            return new MicrosoftGraphContinuationToken(continuationToken, null, null, null, null, false);
        }

        // Split the provider URL from the metadata block that records the overall and current slice bounds.
        int separatorIndex = continuationToken.IndexOf('|');
        string requestUrl = continuationToken[..separatorIndex];
        var values = ParseTokenValues(continuationToken[(separatorIndex + 1)..]);

        // Restore the persisted state exactly as it was serialized so a resumed worker keeps the same slice context.
        return new MicrosoftGraphContinuationToken(
            requestUrl,
            values.TryGetValue("start", out string? overallStart) ? overallStart : null,
            values.TryGetValue("end", out string? overallEnd) ? overallEnd : null,
            values.TryGetValue("sliceStart", out string? sliceStart) ? sliceStart : null,
            values.TryGetValue("sliceEnd", out string? sliceEnd) ? sliceEnd : null,
            false);
    }

    /// <summary>
    /// Advances the token from one Graph response page.
    /// </summary>
    public MicrosoftGraphContinuationToken Advance(string? graphNextLink)
    {
        // Non-calendar resources only need the provider nextLink chain; the final page has no further cursor.
        if (!IsCalendar)
        {
            return string.IsNullOrWhiteSpace(graphNextLink)
                ? new MicrosoftGraphContinuationToken(RequestUrl, null, null, null, null, true)
                : Parse(graphNextLink);
        }

        // While Graph is still paging inside the current slice, preserve the same overall and slice bounds.
        if (!string.IsNullOrWhiteSpace(graphNextLink))
        {
            return Parse(BuildCalendarContinuationToken(graphNextLink, OverallStartDateTime!, OverallEndDateTime!, SliceStartDateTime!, SliceEndDateTime!));
        }

        // Once the current slice is exhausted, derive the next older slice from the persisted bounds.
        if (!TryAdvanceCalendarSlice(this, out string? nextSliceUrl, out string? nextSliceStart, out string? nextSliceEnd))
        {
            // Reaching this point means the export has exhausted the full requested calendar range.
            return new MicrosoftGraphContinuationToken(RequestUrl, OverallStartDateTime, OverallEndDateTime, SliceStartDateTime, SliceEndDateTime, true);
        }

        // Wrap the next slice URL in the same calendar metadata so future resumes know the full export window.
        return Parse(BuildCalendarContinuationToken(nextSliceUrl!, OverallStartDateTime!, OverallEndDateTime!, nextSliceStart!, nextSliceEnd!));
    }

    /// <summary>
    /// Serializes the token to the persisted string wire format.
    /// </summary>
    public override string ToString() => IsCalendar
        ? BuildCalendarContinuationToken(RequestUrl, OverallStartDateTime!, OverallEndDateTime!, SliceStartDateTime!, SliceEndDateTime!)
        : RequestUrl;

    /// <summary>
    /// Determines whether a token string carries calendar slice metadata.
    /// </summary>
    private static bool IsCalendarContinuationToken(string continuationToken) =>
        !string.IsNullOrWhiteSpace(continuationToken) && continuationToken.Contains("|start=", StringComparison.Ordinal);

    /// <summary>
    /// Computes the next older calendar slice when the current slice has no further Graph next-link.
    /// </summary>
    private static bool TryAdvanceCalendarSlice(MicrosoftGraphContinuationToken state, out string? nextSliceUrl, out string? nextSliceStart, out string? nextSliceEnd)
    {
        nextSliceUrl = null;
        nextSliceStart = null;
        nextSliceEnd = null;

        // Reject malformed or incomplete tokens rather than guessing new bounds.
        var overallStart = state.OverallStartDateTime.TryParseAsUtc();
        var currentSliceStart = state.SliceStartDateTime.TryParseAsUtc();
        var currentSliceEnd = state.SliceEndDateTime.TryParseAsUtc();
        if (overallStart is null || currentSliceStart is null || currentSliceEnd is null)
        {
            return false;
        }

        // Stop once the already-downloaded slice reaches the oldest requested timestamp.
        if (currentSliceStart <= overallStart)
        {
            return false;
        }

        // Walk backward in bounded windows because Graph calendarView enforces a maximum span per request.
        var computedSliceEnd = currentSliceStart.Value;
        var computedSliceStart = computedSliceEnd.AddDays(-MaxCalendarSpanDays);
        if (computedSliceStart < overallStart.Value)
        {
            computedSliceStart = overallStart.Value;
        }

        if (computedSliceStart >= computedSliceEnd)
        {
            return false;
        }

        // Rebuild the underlying request URL with the next slice bounds, then reattach the composite token metadata.
        // The current URL may already include a paging cursor, so strip it before starting the next slice.
        nextSliceStart = computedSliceStart.ToUniversalTime().ToString("O");
        nextSliceEnd = computedSliceEnd.ToUniversalTime().ToString("O");
        nextSliceUrl = ReplaceCalendarSliceBounds(state.RequestUrl, nextSliceStart, nextSliceEnd);
        return true;
    }

    /// <summary>
    /// Parses the key/value metadata suffix appended to calendar continuation tokens.
    /// </summary>
    private static Dictionary<string, string> ParseTokenValues(string tokenTail)
    {
        // Use a case-insensitive dictionary so the serialized metadata can be round-tripped without caring about casing.
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string segment in tokenTail.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Skip malformed segments instead of failing the entire token, because the outer token has already been validated.
            int separatorIndex = segment.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            string key = segment[..separatorIndex];
            string value = Uri.UnescapeDataString(segment[(separatorIndex + 1)..]);
            values[key] = value;
        }

        return values;
    }

    /// <summary>
    /// Combines a request URL with the extra metadata needed to resume calendar pagination.
    /// </summary>
    private static string BuildCalendarContinuationToken(string requestUrl, string overallStartDateTime, string overallEndDateTime, string sliceStartDateTime,
        string sliceEndDateTime)
    {
        // Keep the metadata compact and explicit so a persisted token can be inspected during troubleshooting.
        string[] queryParts = [
            $"start={Uri.EscapeDataString(overallStartDateTime)}",
            $"end={Uri.EscapeDataString(overallEndDateTime)}",
            $"sliceStart={Uri.EscapeDataString(sliceStartDateTime)}",
            $"sliceEnd={Uri.EscapeDataString(sliceEndDateTime)}",
        ];

        return $"{requestUrl}|{string.Join("&", queryParts)}";
    }

    /// <summary>
    /// Rewrites the calendar slice bounds inside one Graph request URL.
    /// </summary>
    private static string ReplaceCalendarSliceBounds(string requestUrl, string sliceStartDateTime, string sliceEndDateTime)
    {
        var uri = new Uri(requestUrl);
        var queryValues = ParseQueryString(uri.Query);
        // The next slice must restart at the beginning of the window, so discard any prior pagination cursor.
        queryValues.Remove("$skip");
        queryValues.Remove("$skiptoken");
        queryValues["startDateTime"] = sliceStartDateTime;
        queryValues["endDateTime"] = sliceEndDateTime;

        UriBuilder builder = new(uri)
        {
            Query = BuildQueryString(queryValues),
        };

        return builder.Uri.ToString();
    }

    /// <summary>
    /// Parses one URL query string into decoded key/value pairs.
    /// </summary>
    private static Dictionary<string, string> ParseQueryString(string query)
    {
        // Parse the existing query into a mutable dictionary so slice bounds can be replaced in place.
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string trimmed = query.TrimStart('?');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return values;
        }

        foreach (string segment in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Preserve bare query keys even though Graph usually emits key=value pairs.
            int separatorIndex = segment.IndexOf('=');
            if (separatorIndex < 0)
            {
                values[Uri.UnescapeDataString(segment)] = string.Empty;
                continue;
            }

            string key = Uri.UnescapeDataString(segment[..separatorIndex]);
            string value = Uri.UnescapeDataString(segment[(separatorIndex + 1)..]);
            values[key] = value;
        }

        return values;
    }

    /// <summary>
    /// Serializes decoded query values back into a URL query string.
    /// </summary>
    private static string BuildQueryString(Dictionary<string, string> queryValues) =>
        // Re-encode the mutable query map back into a valid URL query string.
        string.Join("&", queryValues.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

    /// <summary>
    /// Chooses the first calendar slice to request for one overall time window.
    /// </summary>
    private static (DateTime SliceStart, DateTime SliceEnd) GetInitialCalendarSlice(DateTime overallStart, DateTime overallEnd)
    {
        // Start from the newest window so resumable imports persist forward progress toward the present first.
        var sliceEnd = overallEnd;
        var sliceStart = sliceEnd.AddDays(-MaxCalendarSpanDays);
        if (sliceStart < overallStart)
        {
            sliceStart = overallStart;
        }

        return (sliceStart, sliceEnd);
    }

    /// <summary>
    /// Maps each supported resource to its endpoint metadata and default select clause.
    /// </summary>
    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftDownloadResource resource)
    {
        // Each supported resource gets its own default projection so callers can omit select overrides.
        const string defaultEmailSelect =
            "id,changeKey,conversationId,conversationIndex,internetMessageId,subject,from,sender," +
            "toRecipients,ccRecipients,bccRecipients,bodyPreview,sentDateTime," +
            "receivedDateTime,createdDateTime,lastModifiedDateTime";

        const string defaultContactsSelect =
            "id,changeKey,displayName,givenName,surname,companyName,jobTitle,emailAddresses," +
            "businessPhones,homePhones,mobilePhone,categories,personalNotes," +
            "createdDateTime,lastModifiedDateTime";

        const string defaultCalendarSelect =
            "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance," +
            "sensitivity,organizer,attendees,start,end,location,locations,isAllDay," +
            "isCancelled,isOrganizer,showAs,createdDateTime,lastModifiedDateTime,categories,iCalUId";

        return resource switch
        {
            MicrosoftDownloadResource.Email => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            MicrosoftDownloadResource.Calendar => new MicrosoftResourceDefinition("calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    /// <summary>
    /// Builds the concrete Microsoft Graph request URL for one page request.
    /// </summary>
    private static string BuildMicrosoftUrl(string userId, string manifestName, string endpointSegment, string select, string? filter,
        string? startDateTime, string? endDateTime, int pageSize)
    {
        // Calendar uses explicit start/end query parameters, while mail and contacts use the normal Graph list shape.
        if (manifestName == "calendar")
        {
            if (string.IsNullOrWhiteSpace(startDateTime) || string.IsNullOrWhiteSpace(endDateTime))
            {
                throw new InvalidOperationException("Calendar exports require both start and end timestamps.");
            }

            var query = new List<string>
            {
                $"startDateTime={Uri.EscapeDataString(startDateTime)}",
                $"endDateTime={Uri.EscapeDataString(endDateTime)}",
                $"$select={Uri.EscapeDataString(select)}",
                $"$top={pageSize}",
            };

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query.Add($"$filter={Uri.EscapeDataString(filter)}");
            }

            return $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/{endpointSegment}?{string.Join("&", query)}";
        }

        var queryParts = new List<string>
        {
            $"$select={Uri.EscapeDataString(select)}",
            $"$top={pageSize}",
        };

        if (!string.IsNullOrWhiteSpace(filter))
        {
            queryParts.Add($"$filter={Uri.EscapeDataString(filter)}");
        }

        return $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(userId)}/{endpointSegment}?{string.Join("&", queryParts)}";
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);
}
