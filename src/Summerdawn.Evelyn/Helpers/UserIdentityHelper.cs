using Summerdawn.Evelyn.Configuration;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Matches configured user email and name patterns against candidate values.
/// </summary>
public sealed class UserIdentityHelper(IOptions<UserIdentityHelperOptions> options) : IUserIdentityHelper
{
    private readonly string[] userEmailPatterns = GetPatterns(options.Value.User.EmailAddresses);
    private readonly string[] userNamePatterns = GetPatterns(options.Value.User.Names);
    private readonly string[] userProfileUrlPatterns = GetPatterns(options.Value.User.ProfileUrls);

    /// <inheritdoc />
    public bool IsUserEmail(string? value) =>
        MatchesAny(value, userEmailPatterns, NormalizeForEmail);

    /// <inheritdoc />
    public string[] RemoveUserEmails(IEnumerable<string?> values) =>
        RemoveMatches(values, IsUserEmail);

    /// <inheritdoc />
    public bool IsUserName(string? value) =>
        MatchesAny(value, userNamePatterns, NormalizeForName);

    /// <inheritdoc />
    public string[] RemoveUserNames(IEnumerable<string?> values) =>
        RemoveMatches(values, IsUserName);

    /// <inheritdoc />
    public bool IsUserProfileUrl(string? value) =>
        MatchesAny(value, userProfileUrlPatterns, NormalizeForProfileUrl);

    /// <inheritdoc />
    public bool IsUserIdentity(string? address, string? name, string? profileUrl) =>
        IsUserEmail(address) || IsUserName(name) || IsUserProfileUrl(profileUrl);

    /// <summary>
    /// Removes null, blank, and whitespace-only entries and trims the remaining patterns once up front.
    /// </summary>
    private static string[] GetPatterns(IEnumerable<string?> values) => values
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Select(value => value!.Trim())
        .ToArray();

    /// <summary>
    /// Determines whether one trimmed candidate matches any configured pattern.
    /// </summary>
    private static bool MatchesAny(string? value, IReadOnlyList<string> patterns, Func<string?, string> normalize)
    {
        string normalizedValue = normalize(value);
        if (normalizedValue.Length == 0)
        {
            return false;
        }

        return patterns.Any(pattern => MatchesPattern(normalizedValue, pattern, normalize, NormalizePattern(pattern, normalize)));
    }

    /// <summary>
    /// Filters a candidate sequence by trimming values and dropping those that match the configured user patterns.
    /// </summary>
    private static string[] RemoveMatches(IEnumerable<string?> values, Func<string?, bool> predicate) => values
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Select(value => value!.Trim())
        .Where(value => !predicate(value))
        .ToArray();

    /// <summary>
    /// Applies exact matching or one-percent wildcard matching using simple starts-with and ends-with rules.
    /// </summary>
    private static bool MatchesPattern(string value, string pattern, Func<string?, string> normalize, string normalizedPattern)
    {
        if (normalizedPattern.Length == 0)
        {
            return false;
        }

        int wildcardIndex = normalizedPattern.IndexOf('%', StringComparison.Ordinal);
        if (wildcardIndex < 0)
        {
            return string.Equals(value, normalizedPattern, StringComparison.OrdinalIgnoreCase);
        }

        if (normalizedPattern.LastIndexOf('%') != wildcardIndex)
        {
            return string.Equals(value, normalizedPattern, StringComparison.OrdinalIgnoreCase);
        }

        string prefix = normalizedPattern[..wildcardIndex];
        string suffix = normalizedPattern[(wildcardIndex + 1)..];

        if (prefix.Length == 0 && suffix.Length == 0)
        {
            return true;
        }

        if (prefix.Length == 0)
        {
            return value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
        }

        if (suffix.Length == 0)
        {
            return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        return value.Length >= prefix.Length + suffix.Length &&
            value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Trims and lower-cases email addresses for stable matching.
    /// </summary>
    private static string NormalizeForEmail(string? value) =>
        value?.Trim().ToLowerInvariant() ?? string.Empty;

    /// <summary>
    /// Applies the repository's broader name normalization so configured names match common variants.
    /// </summary>
    private static string NormalizeForName(string? value) =>
        ConversionHeuristics.NormalizeName(value);

    /// <summary>
    /// Trims and lower-cases profile URLs for stable matching.
    /// </summary>
    private static string NormalizeForProfileUrl(string? value) =>
        NormalizeWhitespace(value)?.Trim().ToLowerInvariant() ?? string.Empty;

    private static string NormalizePattern(string pattern, Func<string?, string> normalize)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return string.Empty;
        }

        if (pattern.IndexOf('%', StringComparison.Ordinal) < 0)
        {
            return normalize(pattern);
        }

        if (pattern.LastIndexOf('%') != pattern.IndexOf('%', StringComparison.Ordinal))
        {
            return normalize(pattern);
        }

        string[] parts = pattern.Split('%', 2);
        return string.Concat(normalize(parts[0]), "%", normalize(parts[1]));
    }
}
