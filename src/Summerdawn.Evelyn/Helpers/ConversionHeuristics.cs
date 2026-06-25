using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides the normalization, matching, and small inference heuristics shared by conversion and refinement.
/// </summary>
internal static class ConversionHeuristics
{
    internal static readonly HashSet<string> NameStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ai",
        "atelier",
        "birthday",
        "brunch",
        "burn",
        "call",
        "coaching",
        "coffee",
        "conversation",
        "dinner",
        "drinks",
        "event",
        "intro",
        "lunch",
        "meeting",
        "party",
        "pride",
        "talk",
        "video",
        "wedding",
        "work",
        "zurich",
        "zuerich",
    };

    /// <summary>
    /// Normalizes a human name by removing accents, titles, punctuation noise, and inconsistent whitespace.
    /// </summary>
    public static string NormalizeName(string? value)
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
    /// Expands candidate names into normalized lookup keys, including reversed comma-separated forms.
    /// </summary>
    public static string[] NameKeys(params string?[] values)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            string direct = NormalizeName(value);
            if (direct.Length > 0)
            {
                keys.Add(direct);
            }

            if (!value.Contains(',', StringComparison.Ordinal))
            {
                continue;
            }

            string[] parts = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                string reversed = NormalizeName($"{parts[1]} {parts[0]}");
                if (reversed.Length > 0)
                {
                    keys.Add(reversed);
                }
            }
        }

        return keys.ToArray();
    }

    /// <summary>
    /// Produces the normalized value used to index deterministic contact identities by kind.
    /// </summary>
    public static string? IdentityLookupKey(ContactIdentityType identityType, string? value)
    {
        string text = NormalizeWhitespace(value) ?? string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        return identityType is ContactIdentityType.EmailAddress or ContactIdentityType.LinkedInProfileUrl or ContactIdentityType.OutlookContactId
            ? text.ToLowerInvariant()
            : text;
    }

    /// <summary>
    /// Picks the dominant cleaned subject line across a thread-like set of source records.
    /// </summary>
    public static string? SummarizeSubjects(IEnumerable<string?> subjects)
    {
        string[] cleaned = subjects
            .Select(CleanSubject)
            .Where(subject => subject.Length > 0)
            .ToArray();

        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned
            .GroupBy(subject => subject, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Key.Length)
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Key)
            .First();
    }

    /// <summary>
    /// Converts an interaction date range into a short human-readable span in days.
    /// </summary>
    public static string DescribeDaySpan(string? startedAtUtc, string? endedAtUtc)
    {
        var started = DateTimeOffset.ParseUtcish(startedAtUtc);
        var ended = DateTimeOffset.ParseUtcish(endedAtUtc);

        if (started is null)
        {
            return "unknown duration";
        }

        if (ended is null || ended < started)
        {
            ended = started;
        }

        int dayCount = (ended.Value.Date - started.Value.Date).Days + 1;
        return $"{dayCount} {Pluralize(dayCount, "day")}";
    }

    /// <summary>
    /// Selects the singular or plural word form for a count.
    /// </summary>
    public static string Pluralize(int count, string singular, string? plural = null) =>
        count == 1 ? singular : plural ?? $"{singular}s";

    /// <summary>
    /// Normalizes a date-only or date-time string to a UTC-midnight timestamp when possible.
    /// </summary>
    public static string? NormalizeDateToUtcMidnight(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            return dateOnly.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        var parsed = DateTimeOffset.ParseUtcish(value);
        return parsed?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Removes reply/forward prefixes and normalizes whitespace before subject comparison.
    /// </summary>
    private static string CleanSubject(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string result = value.Trim();
        while (true)
        {
            string updated = Regex.Replace(result, @"^(re|fw|fwd|aw|wg)\s*:\s*", string.Empty, RegexOptions.IgnoreCase);
            if (updated == result)
            {
                break;
            }

            result = updated.Trim();
        }

        return NormalizeWhitespace(result) ?? string.Empty;
    }

    /// <summary>
    /// Removes diacritics so name matching remains stable across export variants.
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

}
