using System.Globalization;
using System.Text.RegularExpressions;

namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Parses Microsoft import filters.
/// </summary>
internal static class MicrosoftImportFilter
{
    private const string StartPropertyName = "startAtUtc";
    private const string EndPropertyName = "endAtUtc";

    private static readonly Regex IsoTimestampPattern = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Parses the supported calendar window filter.
    /// </summary>
    /// <param name="filter">The optional calendar OData filter.</param>
    /// <returns>The optional UTC start and end bounds.</returns>
    /// <exception cref="InvalidOperationException">The filter contains unsupported syntax or an invalid timestamp.</exception>
    public static (DateTime? Start, DateTime? End) ParseCalendarWindow(string? filter)
    {
        string[] tokens = string.IsNullOrWhiteSpace(filter)
            ? []
            : filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length is not (0 or 3 or 7))
        {
            throw new InvalidOperationException(
                $"Calendar filters must contain only '{StartPropertyName} gt <timestamp>' and/or '{EndPropertyName} lt <timestamp>' predicates.");
        }

        DateTime? start = null;
        DateTime? end = null;
        for (int index = 0; index < tokens.Length; index += 4)
        {
            if (index > 0 && !string.Equals(tokens[index - 1], "and", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Calendar filter predicates must be joined by 'and'.");
            }

            bool isStart = string.Equals(tokens[index], StartPropertyName, StringComparison.Ordinal);
            bool isEnd = string.Equals(tokens[index], EndPropertyName, StringComparison.Ordinal);
            string expectedOperator = isStart ? "gt" : "lt";
            if ((!isStart && !isEnd) || !string.Equals(tokens[index + 1], expectedOperator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Calendar filters support only '{StartPropertyName} gt <timestamp>' and '{EndPropertyName} lt <timestamp>' predicates.");
            }

            if (!IsoTimestampPattern.IsMatch(tokens[index + 2]) ||
                !DateTimeOffset.TryParse(tokens[index + 2], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedTimestamp))
            {
                throw new InvalidOperationException($"Calendar filter timestamp '{tokens[index + 2]}' is invalid.");
            }

            if (isStart)
            {
                if (start.HasValue)
                {
                    throw new InvalidOperationException($"Calendar filters may contain at most one '{StartPropertyName} gt' predicate.");
                }

                start = parsedTimestamp.UtcDateTime;
            }
            else
            {
                if (end.HasValue)
                {
                    throw new InvalidOperationException($"Calendar filters may contain at most one '{EndPropertyName} lt' predicate.");
                }

                end = parsedTimestamp.UtcDateTime;
            }
        }

        return (start, end);
    }
}
