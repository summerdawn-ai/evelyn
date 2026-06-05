using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Configuration;

namespace Summerdawn.Evelyn.Ingest;

/// <summary>
/// Creates and resumes Microsoft Graph download runs.
/// </summary>
public sealed class MicrosoftRunFactory(IConfiguration configuration)
{
    private static readonly JsonSerializerOptions CamelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Creates a new Microsoft Graph download run.
    /// </summary>
    /// <param name="resource">
    /// The resource name, such as contacts, email, or calendar.
    /// </param>
    /// <param name="output">
    /// The export output root.
    /// </param>
    /// <param name="filter">
    /// The optional OData filter.
    /// </param>
    /// <param name="select">
    /// The optional select override.
    /// </param>
    /// <param name="start">
    /// The optional calendar start timestamp.
    /// </param>
    /// <param name="end">
    /// The optional calendar end timestamp.
    /// </param>
    public MicrosoftRun Create(
        MicrosoftDownloadResource resource, string? output = null, string? filter = null, string? select = null,
        DateTimeOffset? start = null, DateTimeOffset? end = null)
    {
        const int defaultPageSize = 200;

        var settings = GetRunSettings();
        var resourceDefinition = GetResourceDefinition(resource);
        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string outputRoot = Path.GetFullPath(output ?? @".\export\graph");
        string resourceRoot = Path.Combine(outputRoot, IngestPaths.SanitizePathSegment(settings.UserId),
            resourceDefinition.ManifestName);
        string runFolder = Path.Combine(resourceRoot, runTimestamp);
        string actualSelect = string.IsNullOrWhiteSpace(select) ? resourceDefinition.DefaultSelect : select;
        string? startIso = start?.ToUniversalTime().ToString("O");
        string? endIso = end?.ToUniversalTime().ToString("O");

        Directory.CreateDirectory(runFolder);

        return new MicrosoftRun
        {
            Status = "running",
            Resource = resourceDefinition.ManifestName,
            EndpointSegment = resourceDefinition.EndpointSegment,
            UserId = settings.UserId,
            TenantId = settings.TenantId,
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            Filter = NormalizeOptional(filter),
            StartDateTime = startIso,
            EndDateTime = endIso,
            Select = actualSelect,
            NextLink = BuildInitialMicrosoftUrl(
                settings.UserId, resourceDefinition, actualSelect, filter, startIso, endIso, defaultPageSize),
            LastCompletedPageNumber = 0,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = null,
            PageSize = defaultPageSize,
        };
    }

    /// <summary>
    /// Resumes a Microsoft Graph run from an existing run folder.
    /// </summary>
    /// <param name="continueFrom">
    /// The existing run folder.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task<MicrosoftRun> ResumeAsync(string continueFrom, CancellationToken cancellationToken = default)
    {
        string sourceRunFolder = Path.GetFullPath(continueFrom);
        string sourceRunJsonPath = Path.Combine(sourceRunFolder, "run.json");
        string json = await File.ReadAllTextAsync(sourceRunJsonPath, cancellationToken);
        var sourceRun = JsonSerializer.Deserialize<MicrosoftRun>(json, CamelCaseJsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize '{sourceRunJsonPath}'.");

        string runTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        string runFolder = Path.Combine(sourceRun.ResourceRoot, runTimestamp);
        Directory.CreateDirectory(runFolder);

        return new MicrosoftRun
        {
            Status = "running",
            Resource = sourceRun.Resource,
            EndpointSegment = sourceRun.EndpointSegment,
            UserId = sourceRun.UserId,
            TenantId = sourceRun.TenantId,
            OutputRoot = sourceRun.OutputRoot,
            ResourceRoot = sourceRun.ResourceRoot,
            RunFolder = runFolder,
            Filter = sourceRun.Filter,
            StartDateTime = sourceRun.StartDateTime,
            EndDateTime = sourceRun.EndDateTime,
            Select = sourceRun.Select,
            NextLink = sourceRun.NextLink,
            LastCompletedPageNumber = sourceRun.LastCompletedPageNumber,
            StartedAtUtc = DateTimeOffset.UtcNow,
            CompletedAtUtc = null,
            SourceRunFolder = sourceRunFolder,
            PageSize = sourceRun.PageSize,
        };
    }

    private MicrosoftRunSettings GetRunSettings()
    {
        var section = configuration.GetSection("Microsoft");

        return new MicrosoftRunSettings(section["TenantId"]!, section["UserId"]!);
    }

    private static MicrosoftResourceDefinition GetResourceDefinition(MicrosoftDownloadResource resource)
    {
        const string defaultEmailSelect =
            "id,conversationId,conversationIndex,internetMessageId,subject,from,sender," +
            "toRecipients,ccRecipients,bccRecipients,body,bodyPreview,sentDateTime," +
            "receivedDateTime,createdDateTime,lastModifiedDateTime,parentFolderId," +
            "hasAttachments,isRead,webLink";

        const string defaultContactsSelect =
            "id,displayName,givenName,surname,companyName,jobTitle,emailAddresses," +
            "businessPhones,homePhones,mobilePhone,categories,personalNotes," +
            "createdDateTime,lastModifiedDateTime,parentFolderId";

        const string defaultCalendarSelect =
            "id,changeKey,seriesMasterId,type,subject,bodyPreview,body,importance," +
            "sensitivity,organizer,attendees,start,end,location,locations,isAllDay," +
            "isCancelled,showAs,webLink,createdDateTime,lastModifiedDateTime,categories,iCalUId";

        return resource switch
        {
            MicrosoftDownloadResource.Email => new MicrosoftResourceDefinition(
                "email",
                "messages",
                defaultEmailSelect),
            MicrosoftDownloadResource.Calendar => new MicrosoftResourceDefinition(
                "calendar", "calendar/calendarView", defaultCalendarSelect),
            _ => new MicrosoftResourceDefinition("contacts", "contacts", defaultContactsSelect),
        };
    }

    private static string BuildInitialMicrosoftUrl(
        string userId, MicrosoftResourceDefinition resource, string select, string? filter, string? startDateTime,
        string? endDateTime, int pageSize)
    {
        if (resource.ManifestName == "calendar")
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
                + $"{resource.EndpointSegment}?{queryBuilder}";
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
            + $"{resource.EndpointSegment}?{query}";
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed record MicrosoftRunSettings(string TenantId, string UserId);

    private sealed record MicrosoftResourceDefinition(
        string ManifestName, string EndpointSegment, string DefaultSelect);
}
