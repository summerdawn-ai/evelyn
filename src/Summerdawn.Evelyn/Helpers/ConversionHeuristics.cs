using System.Globalization;
using System.Text.RegularExpressions;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides the normalization, matching, and small inference heuristics shared by conversion and refinement.
/// </summary>
internal static class ConversionHeuristics
{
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

}
