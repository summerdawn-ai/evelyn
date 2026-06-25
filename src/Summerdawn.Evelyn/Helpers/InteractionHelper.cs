using System.Text.RegularExpressions;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides interaction-thread helpers for subject and duration shaping.
/// </summary>
public static class InteractionHelper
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
        return $"{dayCount} {ConversionHeuristics.Pluralize(dayCount, "day")}";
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
