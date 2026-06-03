using System.Text.Json;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Calls LinkdAPI and translates its response shape into the normalized public-profile model.
/// </summary>
public sealed class LinkdApiLinkedInProfileClient(
    HttpClient httpClient,
    IOptions<EvelynOptions> options) : ILinkedInProfileClient
{
    private const string SourceKind = "LinkdApi";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <inheritdoc />
    public async Task<LinkedInProfileClientResult?> GetProfileAsync(
        string profileUrl,
        CancellationToken cancellationToken = default)
    {
        string? username = UsernameFromProfileUrl(profileUrl);
        if (string.IsNullOrWhiteSpace(username))
        {
            return null;
        }

        var profileOptions = options.Value.Enrichment.LinkedInProfiles;
        string apiKey = profileOptions.ResolveApiKey();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"profile/full?username={Uri.EscapeDataString(username)}");
        request.Headers.Add("X-linkdapi-apikey", apiKey);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        return TryMapResult(profileUrl, responseJson);
    }

    /// <summary>
    /// Maps the provider response JSON into a normalized client result.
    /// Returns a tombstone result (non-null with null Profile) for a definitive 404 from the API.
    /// Returns null only when the JSON cannot be parsed at all (treats as transient failure).
    /// </summary>
    private static LinkedInProfileClientResult? TryMapResult(string profileUrl, string responseJson)
    {
        try
        {
            var response = JsonSerializer.Deserialize<LinkdApiProfileResponseDto>(responseJson, JsonOptions);
            if (response is null)
            {
                return null;
            }

            // LinkdAPI signals "not found" with HTTP 200 + { "status": 404, "data": null }.
            // Treat this as a definitive tombstone so callers can cache the negative result.
            if (response.Status == 404 || response.Data is null)
            {
                return new LinkedInProfileClientResult(null, responseJson, SourceKind);
            }

            var data = response.Data;

            var positions = (data.Position ?? [])
                .Where(position =>
                    !string.IsNullOrWhiteSpace(position.CompanyName) ||
                    !string.IsNullOrWhiteSpace(position.Title) ||
                    !string.IsNullOrWhiteSpace(position.Description))
                .Select(
                    position => new LinkedInPosition(
                        position.CompanyName?.Trim(),
                        position.Title?.Trim(),
                        position.Description?.Trim(),
                        position.LocationName?.Trim(),
                        BuildDateText(position.StartEndDate?.Start),
                        BuildDateText(position.StartEndDate?.End)))
                .ToArray();

            var profile = new LinkedInProfile(
                profileUrl,
                data.Headline?.Trim(),
                data.Summary?.Trim(),
                data.Geo?.Full?.Trim(),
                data.Industry?.Name?.Trim(),
                positions);

            return new LinkedInProfileClientResult(profile, responseJson, SourceKind);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Formats the partial date returned by LinkdAPI into a compact text value.
    /// </summary>
    private static string? BuildDateText(LinkdApiDatePointDto? point)
    {
        if (point?.Year is not int year)
        {
            return null;
        }

        return point.Month is int month and >= 1 and <= 12
            ? $"{year:D4}-{month:D2}"
            : $"{year:D4}";
    }

    /// <summary>
    /// Extracts the username slug required by LinkdAPI from a public LinkedIn profile URL.
    /// </summary>
    private static string? UsernameFromProfileUrl(string url)
    {
        var match = Regex.Match(url.Trim(), @"linkedin\.com/in/([^/?#]+)", RegexOptions.IgnoreCase);
        return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value.Trim('/').Trim()) : null;
    }

    private sealed record LinkdApiProfileResponseDto(int? Status, LinkdApiProfileDataDto? Data);
    private sealed record LinkdApiProfileDataDto(string? Summary, string? Headline, LinkdApiGeoDto? Geo, LinkdApiIndustryDto? Industry, LinkdApiPositionDto[]? Position);
    private sealed record LinkdApiGeoDto(string? Full);
    private sealed record LinkdApiIndustryDto(string? Name);
    private sealed record LinkdApiPositionDto(string? CompanyName, string? Title, string? Description, string? LocationName, LinkdApiDateRangeDto? StartEndDate);
    private sealed record LinkdApiDateRangeDto(LinkdApiDatePointDto? Start, LinkdApiDatePointDto? End);
    private sealed record LinkdApiDatePointDto(int? Year, int? Month);
}
