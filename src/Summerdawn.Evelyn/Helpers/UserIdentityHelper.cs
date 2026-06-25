using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn;

/// <summary>
/// Matches configured user email and name patterns against candidate values.
/// </summary>
public sealed class UserIdentityHelper(IOptions<UserIdentityHelperOptions> options) : IUserIdentityHelper
{
    private readonly string[] userEmailPatterns = GetPatterns(options.Value.User.EmailAddresses);
    private readonly string[] userNamePatterns = GetPatterns(options.Value.User.Names);

    /// <inheritdoc />
    public bool IsUserEmail(string? value) =>
        MatchesAny(value, userEmailPatterns);

    /// <inheritdoc />
    public string[] RemoveUserEmails(IEnumerable<string?> values) =>
        RemoveMatches(values, IsUserEmail);

    /// <inheritdoc />
    public bool IsUserName(string? value) =>
        MatchesAny(value, userNamePatterns);

    /// <inheritdoc />
    public string[] RemoveUserNames(IEnumerable<string?> values) =>
        RemoveMatches(values, IsUserName);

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
    private static bool MatchesAny(string? value, IReadOnlyList<string> patterns)
    {
        string normalizedValue = Normalize(value);
        if (normalizedValue.Length == 0)
        {
            return false;
        }

        return patterns.Any(pattern => MatchesPattern(normalizedValue, pattern));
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
    private static bool MatchesPattern(string value, string pattern)
    {
        string normalizedPattern = Normalize(pattern);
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
    /// Trims and collapses whitespace for stable matching without applying broader name heuristics.
    /// </summary>
    private static string Normalize(string? value) =>
        ConversionHeuristics.NormalizeWhitespace(value);
}
