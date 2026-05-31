using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Clean;

namespace Summerdawn.Evelyn.Services;

/// <summary>
/// Fetches public LinkedIn profiles via LinkdAPI and stores them in the clean database.
/// </summary>
public sealed class LinkedInProfileEnrichmentService(
    HttpClient httpClient,
    IEvelynCleanRepository repository,
    IOptions<EvelynOptions> options,
    ILogger<LinkedInProfileEnrichmentService> logger)
{
    /// <summary>
    /// Fetches pending public LinkedIn profiles and stores the most recent payload for each profile URL.
    /// </summary>
    /// <param name="force">Whether to re-fetch profiles that were already successfully fetched.</param>
    /// <param name="limit">The maximum number of profiles to fetch.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A summary of the profile enrichment run.</returns>
    public async Task<LinkedInProfileEnrichmentRunResult> EnrichAsync(
        bool force = false,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var profileOptions = options.Value.Enrichment.LinkedInProfiles;
        string apiKey = profileOptions.ResolveApiKey();
        int tierLimitPerMinute = await ReadTierLimitAsync(profileOptions, apiKey, cancellationToken);
        int effectiveRequestsPerMinute = Math.Max(1, (int)Math.Floor(tierLimitPerMinute * 0.9));
        var sleepBetweenRequests = TimeSpan.FromMinutes(1.0 / effectiveRequestsPerMinute);

        var pendingUrls = await repository.LoadPendingLinkedInProfileUrlsAsync(force, limit, cancellationToken);
        if (pendingUrls.Count == 0)
        {
            return new LinkedInProfileEnrichmentRunResult(0, 0, 0);
        }

        int fetchedOk = 0;
        int fetchedErr = 0;
        int skippedNoUsername = 0;

        // --- Refresh the rate limit periodically and persist every fetch attempt, successful or not ---
        for (int index = 0; index < pendingUrls.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string profileUrl = pendingUrls[index];
            string? username = UsernameFromProfileUrl(profileUrl);
            if (username is null)
            {
                skippedNoUsername++;
                logger.LogWarning("Skipping LinkedIn profile URL without username slug: {ProfileUrl}", profileUrl);
                continue;
            }

            if ((index + 1) % Math.Max(profileOptions.RateLimitRefreshEvery, 1) == 0)
            {
                tierLimitPerMinute = await ReadTierLimitAsync(profileOptions, apiKey, cancellationToken);
                effectiveRequestsPerMinute = Math.Max(1, (int)Math.Floor(tierLimitPerMinute * 0.9));
                sleepBetweenRequests = TimeSpan.FromMinutes(1.0 / effectiveRequestsPerMinute);
            }

            (int status, var payload) = await FetchProfileAsync(
                profileOptions,
                apiKey,
                username,
                cancellationToken);

            await repository.UpsertLinkedInProfileAsync(
                ExtractProfileRecord(profileUrl, username, status, payload),
                cancellationToken);

            if (status is >= 200 and < 300)
            {
                fetchedOk++;
            }
            else
            {
                fetchedErr++;
            }

            payload?.Dispose();

            if (index < pendingUrls.Count - 1)
            {
                await Task.Delay(sleepBetweenRequests, cancellationToken);
            }
        }

        logger.LogInformation(
            "LinkedIn profile enrichment completed: ok={FetchedOk}, errors={FetchedErr}, skipped={SkippedNoUsername}",
            fetchedOk,
            fetchedErr,
            skippedNoUsername);

        return new LinkedInProfileEnrichmentRunResult(fetchedOk, fetchedErr, skippedNoUsername);
    }

    /// <summary>
    /// Reads the current LinkdAPI tier limit and falls back to the configured default when unavailable.
    /// </summary>
    private async Task<int> ReadTierLimitAsync(
        LinkedInProfileOptions profileOptions,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "credits/tier/k/");
        request.Headers.Add("X-linkdapi-apikey", apiKey);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return profileOptions.DefaultRequestsPerMinute;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (document.RootElement.TryGetProperty("data", out var dataElement) &&
                dataElement.TryGetProperty("current_tier", out var tierElement) &&
                tierElement.TryGetProperty("limit_per_minute", out var limitElement) &&
                limitElement.TryGetInt32(out int limitPerMinute))
            {
                return limitPerMinute;
            }
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Failed to read LinkdAPI tier information. Falling back to the configured default rate limit.");
        }

        return profileOptions.DefaultRequestsPerMinute;
    }

    /// <summary>
    /// Fetches a LinkedIn profile payload with retry handling for throttling and transient request failures.
    /// </summary>
    private async Task<(int Status, JsonDocument? Payload)> FetchProfileAsync(
        LinkedInProfileOptions profileOptions,
        string apiKey,
        string username,
        CancellationToken cancellationToken)
    {
        int lastStatus = -1;
        string? lastPayloadText = null;

        for (int attempt = 1; attempt <= Math.Max(profileOptions.MaxRetries, 1); attempt++)
        {
            // --- Keep the last status and payload text so failed runs can still be recorded in the database ---
            using var request = new HttpRequestMessage(HttpMethod.Get, $"profile/full?username={Uri.EscapeDataString(username)}");
            request.Headers.Add("X-linkdapi-apikey", apiKey);

            try
            {
                using var response = await httpClient.SendAsync(request, cancellationToken);
                lastStatus = (int)response.StatusCode;
                lastPayloadText = await response.Content.ReadAsStringAsync(cancellationToken);

                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    int retryAfterSeconds = response.Headers.RetryAfter?.Delta is TimeSpan delta
                        ? Math.Max((int)Math.Ceiling(delta.TotalSeconds), profileOptions.RetryWaitSeconds)
                        : profileOptions.RetryWaitSeconds;

                    if (attempt < profileOptions.MaxRetries)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(retryAfterSeconds), cancellationToken);
                        continue;
                    }
                }

                return (
                    lastStatus,
                    lastPayloadText is null
                        ? null
                        : TryParseJson(lastPayloadText));
            }
            catch (HttpRequestException exception)
            {
                logger.LogWarning(
                    exception,
                    "Request error while fetching LinkedIn profile {Username} (attempt {Attempt}/{MaxRetries})",
                    username,
                    attempt,
                    profileOptions.MaxRetries);

                if (attempt < profileOptions.MaxRetries)
                {
                    await Task.Delay(TimeSpan.FromSeconds(profileOptions.RetryWaitSeconds), cancellationToken);
                }
            }
        }

        return (lastStatus, lastPayloadText is null ? null : TryParseJson(lastPayloadText));
    }

    /// <summary>
    /// Extracts the clean record shape stored for a fetched LinkedIn profile, including unsuccessful fetches.
    /// </summary>
    private static LinkedInProfileRecord ExtractProfileRecord(
        string profileUrl,
        string username,
        int status,
        JsonDocument? payload)
    {
        string fetchedAtUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        string? rawJson = payload?.RootElement.GetRawText();

        if (status != 200 || payload is null)
        {
            return new LinkedInProfileRecord(
                profileUrl,
                username,
                null,
                null,
                status,
                fetchedAtUtc,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                rawJson);
        }

        var root = payload.RootElement;
        var data = root.TryGetProperty("data", out var dataElement)
            ? dataElement
            : default;
        var geo = data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("geo", out var geoElement)
            ? geoElement
            : default;
        var industry = data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("industry", out var industryElement)
            ? industryElement
            : default;

        return new LinkedInProfileRecord(
            profileUrl,
            username,
            TryGetInt64(data, "id"),
            TryGetString(data, "urn"),
            status,
            fetchedAtUtc,
            TryGetString(data, "summary"),
            TryGetString(data, "headline"),
            TryGetString(geo, "full"),
            TryGetString(industry, "name"),
            TryGetString(data, "profilePicture"),
            TryGetInt64(data, "followerCount"),
            TryGetInt64(data, "connectionsCount"),
            rawJson);
    }

    private static JsonDocument? TryParseJson(string payload)
    {
        try
        {
            return JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? UsernameFromProfileUrl(string url)
    {
        var match = Regex.Match(url.Trim(), @"linkedin\.com/in/([^/?#]+)", RegexOptions.IgnoreCase);
        return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value.Trim('/').Trim()) : null;
    }

    private static string? TryGetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static long? TryGetInt64(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out long numericValue))
        {
            return numericValue;
        }

        return property.ValueKind == JsonValueKind.String &&
            long.TryParse(property.GetString(), out long parsedValue)
            ? parsedValue
            : null;
    }
}

/// <summary>
/// Represents a LinkedIn profile enrichment run summary.
/// </summary>
public sealed record LinkedInProfileEnrichmentRunResult(
    int FetchedOk,
    int FetchedErrors,
    int SkippedNoUsername);
