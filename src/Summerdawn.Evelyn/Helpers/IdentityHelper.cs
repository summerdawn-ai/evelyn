using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides canonical display-name keys and overlap checks for identity comparison.
/// </summary>
public static class IdentityHelper
{
    /// <summary>
    /// Builds the normalized key used for comparing display names.
    /// </summary>
    public static string GetNameKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string cleaned = StripAccents(value);
        cleaned = Regex.Replace(cleaned, @"\([^)]*\)", " ");
        cleaned = cleaned.Replace("&", " and ", StringComparison.Ordinal);
        cleaned = cleaned.Replace("’", "'", StringComparison.Ordinal);
        cleaned = cleaned.ToLowerInvariant();

        string[] tokens = Regex.Matches(cleaned, "[a-z0-9']+")
            .Select(match => match.Value)
            .Where(token => token is not ("mr" or "mrs" or "ms" or "dr" or "prof" or "phd" or "mba" or "msc" or "bsc"))
            .ToArray();

        return string.Join(" ", tokens);
    }

    /// <summary>
    /// Trims and lower-cases email addresses for stable matching.
    /// </summary>
    public static string NormalizeEmail(string? value) =>
        value?.Trim().ToLowerInvariant() ?? string.Empty;

    /// <summary>
    /// Canonicalizes phone numbers into an E.164-style storage form.
    /// </summary>
    public static string NormalizePhoneNumber(string? value)
    {
        string text = NormalizeWhitespace(value) ?? string.Empty;
        if (text.Length == 0)
        {
            return string.Empty;
        }

        if (text.StartsWith("00", StringComparison.Ordinal))
        {
            text = $"+{text[2..]}";
        }

        var canonical = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (char.IsDigit(ch))
            {
                canonical.Append(ch);
                continue;
            }

            if (ch == '+' && i == 0)
            {
                canonical.Append(ch);
            }
        }

        if (canonical.Length == 0)
        {
            return string.Empty;
        }

        if (canonical[0] != '+')
        {
            canonical.Insert(0, '+');
        }

        return canonical.ToString();
    }

    /// <summary>
    /// Trims and lower-cases profile URLs for stable matching.
    /// </summary>
    public static string NormalizeProfileUrl(string? value) =>
        NormalizeWhitespace(value)?.Trim().ToLowerInvariant() ?? string.Empty;

    /// <summary>
    /// Normalizes a name for fuzzy comparison by stripping accents and punctuation noise.
    /// </summary>
    private static string StripAccents(string value)
    {
        string normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (char character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Compares a display name against a set of candidate names using normalized full, first, and last-name keys.
    /// </summary>
    public static bool IsOverlappingName(string? name, IReadOnlyList<string> candidateNames)
    {
        var nameKeys = BuildNameKeys(name);
        if (nameKeys.Count == 0)
        {
            return false;
        }

        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidateNames)
        {
            candidateKeys.UnionWith(BuildNameKeys(candidate));
        }

        return nameKeys.Overlaps(candidateKeys);
    }

    /// <summary>
    /// Expands a single name into the keys used by overlap checks.
    /// </summary>
    private static HashSet<string> BuildNameKeys(string? name)
    {
        string normalized = GetNameKey(name);
        if (normalized.Length == 0)
        {
            return [];
        }

        string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalized };
        if (tokens.Length > 0)
        {
            keys.Add(tokens[0]);
            keys.Add(tokens[^1]);
        }

        return keys;
    }
}
