using System.Globalization;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides the normalization, matching, and small inference heuristics shared by conversion and refinement.
/// </summary>
internal static class ConversionHeuristics
{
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

}
