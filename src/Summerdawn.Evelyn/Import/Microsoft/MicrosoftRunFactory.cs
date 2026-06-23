using System.Text;
using System.Text.Json;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Creates and resumes Microsoft Graph download runs.
/// </summary>
public sealed class MicrosoftRunFactory(IOptions<MicrosoftConnectorOptions> options)
{
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Creates a new Microsoft Graph download run.
    /// </summary>
    /// <param name="resource">The resource name, such as contacts, email, or calendar.</param>
    /// <param name="output">The export output root.</param>
    /// <param name="filter">The optional OData filter.</param>
    /// <param name="select">The optional select override.</param>
    /// <param name="start">The optional calendar start timestamp.</param>
    /// <param name="end">The optional calendar end timestamp.</param>
    public MicrosoftRun Create(MicrosoftDownloadResource resource, string? output = null, string? filter = null, string? select = null, DateTimeOffset? start = null, DateTimeOffset? end = null)
    {
        const int defaultPageSize = 200;

        string tenantId = options.Value.TenantId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:TenantId' configuration.");
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        var resourceDefinition = GetResourceDefinition(resource);
        if (resourceDefinition.ManifestName == "calendar" && start is null && end is null)
        {
            end = DateTimeOffset.UtcNow.Date.AddDays(1).AddTicks(-1);
            start = end.Value.AddDays(-7300);
        }

        if (resourceDefinition.ManifestName == "calendar" && (start is null || end is null))
        {
            throw new InvalidOperationException("Calendar exports require both start and end timestamps, or neither to use the default 20-year window.");
        }

        var sliceStart = start;
        var sliceEnd = end;
        if (resourceDefinition.ManifestName == "calendar")
        {
            (sliceStart, sliceEnd) = GetInitialCalendarSlice(start!.Value, end!.Value);
        }

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output ?? Path.Combine(ImportPaths.DefaultLocalAppDataRoot, "Export"));
        string resourceRoot = Path.Combine(outputRoot, "Microsoft", ImportPaths.SanitizePathSegment(userId), resourceDefinition.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);
        string actualSelect = string.IsNullOrWhiteSpace(select) ? resourceDefinition.DefaultSelect : select;
        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");
        string? sliceStartIso = sliceStart?.ToUniversalTime().ToString("O");
        string? sliceEndIso = sliceEnd?.ToUniversalTime().ToString("O");

        Directory.CreateDirectory(runFolder);

        return new MicrosoftRun
        {
            Status = "running",
            Resource = resourceDefinition.ManifestName,
            EndpointSegment = resourceDefinition.EndpointSegment,
            UserId = userId,
            TenantId = tenantId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            Filter = NormalizeOptional(filter),
            StartDateTime = startIso,
            EndDateTime = endIso,
            CalendarSliceStartDateTime = sliceStartIso,
            CalendarSliceEndDateTime = sliceEndIso,
            Select = actualSelect,
            NextLink = BuildMicrosoftUrl(userId, resourceDefinition.ManifestName, resourceDefinition.EndpointSegment, actualSelect, filter, sliceStartIso, sliceEndIso, defaultPageSize),
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            PageSize = defaultPageSize,
        };
    }

    /// <summary>
    /// Resumes a Microsoft Graph run from an existing run folder.
    /// </summary>
    /// <param name="runFolder">The existing run folder.</param>
    /// <param name="cancellationToken">Cancels run restoration.</param>
    public async Task<MicrosoftRun> ResumeAsync(string runFolder, CancellationToken cancellationToken = default)
    {
        string sourceRunFolder = Path.GetFullPath(runFolder);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");
        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<MicrosoftRun>(json, CamelCaseJsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        sourceRun.CalendarSliceStartDateTime ??= sourceRun.StartDateTime;
        sourceRun.CalendarSliceEndDateTime ??= sourceRun.EndDateTime;
        return sourceRun;
    }

    public string[] GetResourceRoots(MicrosoftDownloadResource resource)
    {
        string userId = options.Value.UserId ?? throw new InvalidOperationException("Missing 'Evelyn:Connectors:Microsoft:UserId' configuration.");
        return [
            Path.Combine(
                ImportPaths.DefaultLocalAppDataRoot,
                "Export",
                "Microsoft",
                ImportPaths.SanitizePathSegment(userId),
                resource.ToString().ToLowerInvariant()),
        ];
    }

    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftDownloadResource resource)
    {
        const string defaultEmailSelect =
            "id,changeKey,conversationId,conversationIndex,internetMessageId,subject,from,sender," +
            "toRecipients,ccRecipients,bccRecipients,body,bodyPreview,sentDateTime," +
            "receivedDateTime,createdDateTime,lastModifiedDateTime,parentFolderId," +
            "hasAttachments,isRead,webLink";

        const string defaultContactsSelect =
            "id,changeKey,displayName,givenName,surname,companyName,jobTitle,emailAddresses," +
            "businessPhones,homePhones,mobilePhone,categories,personalNotes," +
            "createdDateTime,lastModifiedDateTime,parentFolderId";

        const string defaultCalendarSelect =
            "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance," +
            "sensitivity,organizer,attendees,start,end,location,locations,isAllDay," +
            "isCancelled,showAs,webLink,createdDateTime,lastModifiedDateTime,categories,iCalUId";

        return resource switch
        {
            MicrosoftDownloadResource.Email => new MicrosoftResourceDefinition("email", "messages", defaultEmailSelect),
            MicrosoftDownloadResource.Calendar => new MicrosoftResourceDefinition("calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    internal static string BuildMicrosoftUrl(string userId, string manifestName, string endpointSegment, string select, string? filter, string? startDateTime, string? endDateTime, int pageSize)
    {
        if (manifestName == "calendar")
        {
            if (string.IsNullOrWhiteSpace(startDateTime) || string.IsNullOrWhiteSpace(endDateTime))
            {
                throw new InvalidOperationException("Calendar exports require both start and end timestamps.");
            }

            var queryBuilder = new StringBuilder();
            queryBuilder.Append($"startDateTime={Uri.EscapeDataString(startDateTime)}");
            queryBuilder.Append($"&endDateTime={Uri.EscapeDataString(endDateTime)}");
            queryBuilder.Append($"&$select={Uri.EscapeDataString(select)}");
            queryBuilder.Append($"&$top={pageSize}");
            if (!string.IsNullOrWhiteSpace(filter))
            {
                queryBuilder.Append($"&$filter={Uri.EscapeDataString(filter)}");
            }

            string escapedUserId = Uri.EscapeDataString(userId);
            return $"https://graph.microsoft.com/v1.0/users/{escapedUserId}/"
                + $"{endpointSegment}?{queryBuilder}";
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

        string query = string.Join("&", queryParts);
        string escapedBaseUserId = Uri.EscapeDataString(userId);
        return $"https://graph.microsoft.com/v1.0/users/{escapedBaseUserId}/"
            + $"{endpointSegment}?{query}";
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static (DateTimeOffset sliceStart, DateTimeOffset sliceEnd) GetInitialCalendarSlice(DateTimeOffset start, DateTimeOffset end)
    {
        const int maxCalendarSpanDays = 1825;

        var sliceEnd = end;
        var sliceStart = sliceEnd.AddDays(-maxCalendarSpanDays);
        if (sliceStart < start)
        {
            sliceStart = start;
        }

        return (sliceStart, sliceEnd);
    }

    private sealed record MicrosoftResourceDefinition(string ManifestName, string EndpointSegment, string DefaultSelect);
}
