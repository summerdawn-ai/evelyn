using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Calls the Apify LinkedIn profile actor and translates its response shape into the normalized public-profile model.
/// </summary>
public sealed class ApifyLinkedInProfileClient(HttpClient httpClient, ILogger<ApifyLinkedInProfileClient> logger) : ILinkedInProfileClient
{
    private const string SourceKind = "Apify";
    private const string ProfileScraperMode = "Profile details no email ($4 per 1k)";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal HttpClient HttpClient => httpClient;

    /// <inheritdoc />
    public async Task<LinkedInProfileClientResult?> GetProfileAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "run-sync-get-dataset-items")
        {
            Content = JsonContent.Create(new ApifyRunInputDto(ProfileScraperMode, [profileUrl]), options: RequestJsonOptions),
        };

        using var response = await httpClient.SendAsync(request, cancellationToken);
        string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new LinkedInProfileClientResult(null, responseJson, SourceKind);
        }

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Apify LinkedIn profile download failed for {ProfileUrl} with HTTP {StatusCode}.", profileUrl, (int)response.StatusCode);
            return null;
        }

        var result = TryMapResult(profileUrl, responseJson);
        if (result?.Profile is not null)
        {
            logger.LogInformation("Downloaded LinkedIn profile {ProfileUrl} from Apify.", profileUrl);
        }
        else
        {
            logger.LogWarning("Apify LinkedIn profile download did not produce a cacheable profile for {ProfileUrl}.", profileUrl);
        }

        return result;
    }

    /// <summary>
    /// Maps the provider response JSON into a normalized client result.
    /// Returns a tombstone result when the actor confirms the profile does not exist.
    /// Returns <see langword="null"/> only when the response cannot be parsed or should be treated as transient.
    /// </summary>
    private static LinkedInProfileClientResult? TryMapResult(string profileUrl, string responseJson)
    {
        try
        {
            var response = JsonSerializer.Deserialize<ApifyProfileDto[]>(responseJson, JsonOptions);
            if (response is null)
            {
                return null;
            }

            if (response.Length == 0)
            {
                return new LinkedInProfileClientResult(null, responseJson, SourceKind);
            }

            var profileDto = response[0];
            if (profileDto.Status is >= 400)
            {
                return profileDto.Status == 404
                    ? new LinkedInProfileClientResult(null, responseJson, SourceKind)
                    : null;
            }

            var positionsSource = profileDto.Experience is { Length: > 0 }
                ? profileDto.Experience
                : profileDto.CurrentPosition ?? [];

            var positions = positionsSource
                .Where(position =>
                    !string.IsNullOrWhiteSpace(position.CompanyName) ||
                    !string.IsNullOrWhiteSpace(position.Position) ||
                    !string.IsNullOrWhiteSpace(position.Description))
                .Select(position => new LinkedInPosition(position.CompanyName?.Trim(),
                        position.Position?.Trim(),
                        position.Description?.Trim(),
                        position.Location?.Trim(),
                        BuildDateText(position.StartDate),
                        BuildDateText(position.EndDate)))
                .ToArray();

            var profile = new LinkedInProfile(profileUrl, profileDto.Headline?.Trim(),
                profileDto.About?.Trim(),
                profileDto.Location?.LinkedinText?.Trim() ?? profileDto.Location?.Parsed?.Text?.Trim(),
                ResolveIndustry(profileDto),
                positions);

            return new LinkedInProfileClientResult(profile, responseJson, SourceKind);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Picks the first usable industry label from the current or historical company data.
    /// </summary>
    private static string? ResolveIndustry(ApifyProfileDto profile)
    {
        IEnumerable<ApifyExperienceDto> positions = profile.CurrentPosition ?? [];
        if (profile.Experience is { Length: > 0 })
        {
            positions = positions.Concat(profile.Experience);
        }

        return positions
            .SelectMany(position => position.Company?.Industries ?? [])
            .Select(industry => industry.Title?.Trim() ?? industry.Name?.Trim())
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    /// <summary>
    /// Formats the partial date returned by Apify into a compact text value.
    /// </summary>
    private static string? BuildDateText(ApifyDateDto? point)
    {
        if (!string.IsNullOrWhiteSpace(point?.Text))
        {
            return point.Text.Trim();
        }

        if (point?.Year is not int year)
        {
            return null;
        }

        return !string.IsNullOrWhiteSpace(point.Month)
            ? $"{point.Month.Trim()} {year:D4}"
            : $"{year:D4}";
    }

    private sealed record ApifyRunInputDto(string ProfileScraperMode, string[] Queries);
    private sealed record ApifyProfileDto(int? Status, string? Headline, string? About, ApifyLocationDto? Location, ApifyExperienceDto[]? CurrentPosition, ApifyExperienceDto[]? Experience);
    private sealed record ApifyLocationDto(string? LinkedinText, ApifyParsedLocationDto? Parsed);
    private sealed record ApifyParsedLocationDto(string? Text);
    private sealed record ApifyExperienceDto(string? Position, string? Location, string? CompanyName, string? Description, ApifyDateDto? StartDate, ApifyDateDto? EndDate, ApifyCompanyDto? Company);
    private sealed record ApifyDateDto(string? Text, string? Month, int? Year);
    private sealed record ApifyCompanyDto(ApifyIndustryDto[]? Industries);
    private sealed record ApifyIndustryDto(string? Name, string? Title);
}
