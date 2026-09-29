using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides shared validation for import filter settings.
/// </summary>
public static class ImportFilterHelper
{
    private const string CalendarStartPropertyName = "startAtUtc";
    private const string CalendarEndPropertyName = "endAtUtc";
    private const string LinkedInConnectionPropertyName = "connectedOn";
    private const string LinkedInMessagePropertyName = "sentAtUtc";

    private static readonly Regex IsoTimestampPattern = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex IsoDurationPattern = new(
        @"^P(?:(?<years>\d+)Y)?(?:(?<months>\d+)M)?(?:(?<weeks>\d+)W)?(?:(?<days>\d+)D)?(?:T(?:(?<hours>\d+)H)?(?:(?<minutes>\d+)M)?(?:(?<seconds>\d+(?:[.,]\d+)?)S)?)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Builds a maximum-age filter for a Microsoft interaction resource.
    /// </summary>
    internal static string? GetMicrosoftFilter(MicrosoftImportResource resource, string? interactionMaxAge, DateTimeOffset? nowUtc = null)
    {
        ValidateInteractionMaxAge(interactionMaxAge);
        if (string.IsNullOrWhiteSpace(interactionMaxAge) || resource == MicrosoftImportResource.Contacts)
        {
            return null;
        }

        string cutoff = ParseInteractionMaxAge(interactionMaxAge, nowUtc).ToString("O", CultureInfo.InvariantCulture);
        return resource switch
        {
            MicrosoftImportResource.Email => $"receivedDateTime gt {cutoff}",
            MicrosoftImportResource.Calendar => $"{CalendarStartPropertyName} gt {cutoff}",
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unsupported Microsoft import resource."),
        };
    }

    /// <summary>
    /// Builds a maximum-age filter for a LinkedIn interaction resource.
    /// </summary>
    internal static string? GetLinkedInFilter(LinkedInImportResource resource, string? interactionMaxAge, DateTimeOffset? nowUtc = null)
    {
        ValidateInteractionMaxAge(interactionMaxAge);
        if (string.IsNullOrWhiteSpace(interactionMaxAge) || resource == LinkedInImportResource.Connections)
        {
            return null;
        }

        string cutoff = ParseInteractionMaxAge(interactionMaxAge, nowUtc).ToString("O", CultureInfo.InvariantCulture);
        return resource switch
        {
            LinkedInImportResource.Inbox => $"{LinkedInMessagePropertyName} gt {cutoff}",
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unsupported LinkedIn import resource."),
        };
    }

    /// <summary>
    /// Parses the supported Microsoft calendar window filter.
    /// </summary>
    /// <param name="filter">The optional calendar OData filter.</param>
    /// <returns>The optional UTC start and end bounds.</returns>
    /// <exception cref="InvalidOperationException">The filter contains unsupported syntax or an invalid timestamp.</exception>
    internal static (DateTime? Start, DateTime? End) ParseMicrosoftCalendarWindow(string? filter)
    {
        string[] tokens = string.IsNullOrWhiteSpace(filter)
            ? []
            : filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length is not (0 or 3 or 7))
        {
            throw new InvalidOperationException(
                $"Calendar filters must contain only '{CalendarStartPropertyName} gt <timestamp>' and/or '{CalendarEndPropertyName} lt <timestamp>' predicates.");
        }

        DateTime? start = null;
        DateTime? end = null;
        for (int index = 0; index < tokens.Length; index += 4)
        {
            if (index > 0 && !string.Equals(tokens[index - 1], "and", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Calendar filter predicates must be joined by 'and'.");
            }

            bool isStart = string.Equals(tokens[index], CalendarStartPropertyName, StringComparison.Ordinal);
            bool isEnd = string.Equals(tokens[index], CalendarEndPropertyName, StringComparison.Ordinal);
            string expectedOperator = isStart ? "gt" : "lt";
            if ((!isStart && !isEnd) || !string.Equals(tokens[index + 1], expectedOperator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Calendar filters support only '{CalendarStartPropertyName} gt <timestamp>' and '{CalendarEndPropertyName} lt <timestamp>' predicates.");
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
                    throw new InvalidOperationException($"Calendar filters may contain at most one '{CalendarStartPropertyName} gt' predicate.");
                }

                start = parsedTimestamp.UtcDateTime;
            }
            else
            {
                if (end.HasValue)
                {
                    throw new InvalidOperationException($"Calendar filters may contain at most one '{CalendarEndPropertyName} lt' predicate.");
                }

                end = parsedTimestamp.UtcDateTime;
            }
        }

        return (start, end);
    }

    /// <summary>
    /// Parses supported predicates for one LinkedIn resource.
    /// </summary>
    /// <exception cref="InvalidOperationException">The filter contains unsupported syntax or an invalid date.</exception>
    internal static LinkedInImportFilter? ParseLinkedInFilter(string? filter, LinkedInImportResource resource)
    {
        string[] tokens = string.IsNullOrWhiteSpace(filter)
            ? []
            : filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return null;
        }

        if ((tokens.Length - 3) % 4 != 0)
        {
            throw CreateInvalidLinkedInFilterException(resource);
        }

        string expectedProperty = resource == LinkedInImportResource.Inbox
            ? LinkedInMessagePropertyName
            : LinkedInConnectionPropertyName;
        var predicates = new List<LinkedInImportFilter.Predicate>();
        for (int index = 0; index < tokens.Length; index += 4)
        {
            if (index > 0 && !string.Equals(tokens[index - 1], "and", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("LinkedIn filter predicates must be joined by 'and'.");
            }

            if (!string.Equals(tokens[index], expectedProperty, StringComparison.Ordinal) ||
                !TryParseOperator(tokens[index + 1], out var comparisonOperator))
            {
                throw CreateInvalidLinkedInFilterException(resource);
            }

            if (resource == LinkedInImportResource.Connections)
            {
                if (!DateOnly.TryParseExact(tokens[index + 2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
                {
                    throw new InvalidOperationException($"LinkedIn filter date '{tokens[index + 2]}' must use the yyyy-MM-dd format.");
                }

                predicates.Add(new LinkedInImportFilter.Predicate(comparisonOperator, connectedOn, null));
            }
            else
            {
                if (!IsoTimestampPattern.IsMatch(tokens[index + 2]) ||
                    !DateTimeOffset.TryParse(tokens[index + 2], CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var sentAtUtc))
                {
                    throw new InvalidOperationException($"LinkedIn filter timestamp '{tokens[index + 2]}' must be an ISO 8601 timestamp.");
                }

                predicates.Add(new LinkedInImportFilter.Predicate(comparisonOperator, null, sentAtUtc.UtcDateTime));
            }
        }

        return new LinkedInImportFilter(resource, [.. predicates]);
    }

    /// <summary>
    /// Determines whether a LinkedIn snapshot satisfies every configured predicate.
    /// </summary>
    internal static bool MatchesLinkedInFilter(LinkedInImportFilter filter, JsonObject snapshot)
    {
        if (filter.Resource == LinkedInImportResource.Connections)
        {
            if (snapshot["Connected On"] is not JsonValue value || !value.TryGetValue<string>(out string? rawDate) ||
                !DateOnly.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
            {
                return false;
            }

            return filter.Predicates.All(predicate => Compare(connectedOn, predicate.DateOnlyValue!.Value, predicate.Operator));
        }

        if (snapshot["DATE"] is not JsonValue dateValue || !dateValue.TryGetValue<string>(out string? rawTimestamp) ||
            !TryParseLinkedInMessageTimestampUtc(rawTimestamp, out var timestampUtc))
        {
            return false;
        }

        return filter.Predicates.All(predicate => Compare(timestampUtc, predicate.TimestampValue!.Value, predicate.Operator));
    }

    /// <summary>
    /// Parses a LinkedIn inbox source timestamp as UTC.
    /// </summary>
    internal static bool TryParseLinkedInMessageTimestampUtc(string? raw, out DateTime timestampUtc)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            timestampUtc = default;
            return false;
        }

        // LinkedIn emits values like "2024-06-01 12:34:56 UTC".
        string normalized = raw.Trim().Replace(" UTC", "Z").Replace(' ', 'T');
        if (DateTime.TryParseExact(normalized, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestampUtc))
        {
            return true;
        }

        return DateTime.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestampUtc);
    }

    /// <summary>
    /// Validates an optional configured interaction maximum age.
    /// </summary>
    public static void ValidateInteractionMaxAge(string? interactionMaxAge)
    {
        if (!string.IsNullOrWhiteSpace(interactionMaxAge))
        {
            _ = ParseInteractionMaxAge(interactionMaxAge);
        }
    }

    /// <summary>
    /// Parses a configured ISO 8601 duration or timestamp into a UTC cutoff.
    /// </summary>
    internal static DateTimeOffset ParseInteractionMaxAge(string interactionMaxAge, DateTimeOffset? nowUtc = null) =>
        GetCutoff(interactionMaxAge, nowUtc ?? DateTimeOffset.UtcNow);

    private static DateTimeOffset GetCutoff(string interactionMaxAge, DateTimeOffset nowUtc)
    {
        string value = interactionMaxAge.Trim();
        if (IsoTimestampPattern.IsMatch(value) &&
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var timestamp))
        {
            return timestamp;
        }

        var duration = IsoDurationPattern.Match(value);
        if (!duration.Success || !HasDurationValue(duration) || value.EndsWith("T", StringComparison.OrdinalIgnoreCase) ||
            duration.Groups["weeks"].Success && HasOtherDurationComponents(duration))
        {
            throw CreateInvalidMaxAgeException(interactionMaxAge);
        }

        try
        {
            if (!HasNonZeroDurationValue(duration))
            {
                throw CreateInvalidMaxAgeException(interactionMaxAge);
            }

            var cutoff = nowUtc.ToUniversalTime();
            cutoff = cutoff.AddYears(-ParseInteger(duration, "years"));
            cutoff = cutoff.AddMonths(-ParseInteger(duration, "months"));
            cutoff = cutoff.AddDays(-ParseInteger(duration, "weeks") * 7d);
            cutoff = cutoff.AddDays(-ParseInteger(duration, "days"));
            cutoff = cutoff.AddHours(-ParseInteger(duration, "hours"));
            cutoff = cutoff.AddMinutes(-ParseInteger(duration, "minutes"));
            cutoff = cutoff.Subtract(TimeSpan.FromSeconds(ParseSeconds(duration)));
            return cutoff;
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or FormatException)
        {
            throw CreateInvalidMaxAgeException(interactionMaxAge, ex);
        }
    }

    private static bool TryParseOperator(string value, out LinkedInImportFilter.ComparisonOperator comparisonOperator)
    {
        comparisonOperator = value.ToLowerInvariant() switch
        {
            "gt" => LinkedInImportFilter.ComparisonOperator.GreaterThan,
            "lt" => LinkedInImportFilter.ComparisonOperator.LessThan,
            "ge" => LinkedInImportFilter.ComparisonOperator.GreaterThanOrEqual,
            "le" => LinkedInImportFilter.ComparisonOperator.LessThanOrEqual,
            "eq" => LinkedInImportFilter.ComparisonOperator.Equal,
            _ => (LinkedInImportFilter.ComparisonOperator)(-1),
        };
        return Enum.IsDefined(comparisonOperator);
    }

    private static bool Compare(DateOnly actual, DateOnly expected, LinkedInImportFilter.ComparisonOperator comparisonOperator) =>
        comparisonOperator switch
        {
            LinkedInImportFilter.ComparisonOperator.GreaterThan => actual > expected,
            LinkedInImportFilter.ComparisonOperator.LessThan => actual < expected,
            LinkedInImportFilter.ComparisonOperator.GreaterThanOrEqual => actual >= expected,
            LinkedInImportFilter.ComparisonOperator.LessThanOrEqual => actual <= expected,
            LinkedInImportFilter.ComparisonOperator.Equal => actual == expected,
            _ => throw new InvalidOperationException($"Unsupported comparison operator '{comparisonOperator}'."),
        };

    private static bool Compare(DateTime actualUtc, DateTime expectedUtc, LinkedInImportFilter.ComparisonOperator comparisonOperator) =>
        comparisonOperator switch
        {
            LinkedInImportFilter.ComparisonOperator.GreaterThan => actualUtc > expectedUtc,
            LinkedInImportFilter.ComparisonOperator.LessThan => actualUtc < expectedUtc,
            LinkedInImportFilter.ComparisonOperator.GreaterThanOrEqual => actualUtc >= expectedUtc,
            LinkedInImportFilter.ComparisonOperator.LessThanOrEqual => actualUtc <= expectedUtc,
            LinkedInImportFilter.ComparisonOperator.Equal => actualUtc == expectedUtc,
            _ => throw new InvalidOperationException($"Unsupported comparison operator '{comparisonOperator}'."),
        };

    private static InvalidOperationException CreateInvalidLinkedInFilterException(LinkedInImportResource resource)
    {
        string property = resource == LinkedInImportResource.Inbox ? LinkedInMessagePropertyName : LinkedInConnectionPropertyName;
        string format = resource == LinkedInImportResource.Inbox ? "<ISO-8601 timestamp>" : "<yyyy-MM-dd date>";
        return new InvalidOperationException(
            $"LinkedIn {resource} filters support only '{property} gt|lt|ge|le|eq {format}' predicates joined by 'and'.");
    }

    private static int ParseInteger(Match duration, string component) =>
        duration.Groups[component].Success
            ? int.Parse(duration.Groups[component].Value, NumberStyles.None, CultureInfo.InvariantCulture)
            : 0;

    private static double ParseSeconds(Match duration) =>
        duration.Groups["seconds"].Success
            ? double.Parse(duration.Groups["seconds"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)
            : 0;

    private static bool HasDurationValue(Match duration) =>
        duration.Groups["years"].Success || duration.Groups["months"].Success || duration.Groups["weeks"].Success ||
        duration.Groups["days"].Success || duration.Groups["hours"].Success || duration.Groups["minutes"].Success ||
        duration.Groups["seconds"].Success;

    private static bool HasNonZeroDurationValue(Match duration) =>
        new[] { "years", "months", "weeks", "days", "hours", "minutes", "seconds" }
            .Any(component => duration.Groups[component].Value.Any(character => character is >= '1' and <= '9'));

    private static bool HasOtherDurationComponents(Match duration) =>
        duration.Groups["years"].Success || duration.Groups["months"].Success || duration.Groups["days"].Success ||
        duration.Groups["hours"].Success || duration.Groups["minutes"].Success || duration.Groups["seconds"].Success;

    private static FormatException CreateInvalidMaxAgeException(string value, Exception? innerException = null) =>
        new($"Interaction max age '{value}' must be a positive ISO 8601 duration or a timestamp with a timezone.", innerException);
}
