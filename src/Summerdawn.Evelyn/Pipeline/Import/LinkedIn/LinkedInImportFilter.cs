using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Parses and evaluates supported client-side LinkedIn import filters.
/// </summary>
internal sealed class LinkedInImportFilter
{
    private const string ConnectionPropertyName = "connectedOn";
    private const string MessagePropertyName = "sentAtUtc";

    private static readonly Regex IsoTimestampPattern = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly LinkedInImportResource resource;
    private readonly Predicate[] predicates;

    private LinkedInImportFilter(LinkedInImportResource resource, Predicate[] predicates)
    {
        this.resource = resource;
        this.predicates = predicates;
    }

    /// <summary>
    /// Parses the supported predicates for one LinkedIn resource.
    /// </summary>
    /// <exception cref="InvalidOperationException">The filter contains unsupported syntax or an invalid date.</exception>
    public static LinkedInImportFilter? Parse(string? filter, LinkedInImportResource resource)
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
            throw CreateInvalidFilterException(resource);
        }

        string expectedProperty = resource == LinkedInImportResource.Inbox ? MessagePropertyName : ConnectionPropertyName;
        var predicates = new List<Predicate>();
        for (int index = 0; index < tokens.Length; index += 4)
        {
            if (index > 0 && !string.Equals(tokens[index - 1], "and", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("LinkedIn filter predicates must be joined by 'and'.");
            }

            if (!string.Equals(tokens[index], expectedProperty, StringComparison.Ordinal) ||
                !TryParseOperator(tokens[index + 1], out var comparisonOperator))
            {
                throw CreateInvalidFilterException(resource);
            }

            if (resource == LinkedInImportResource.Connections)
            {
                if (!DateOnly.TryParseExact(tokens[index + 2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
                {
                    throw new InvalidOperationException($"LinkedIn filter date '{tokens[index + 2]}' must use the yyyy-MM-dd format.");
                }

                predicates.Add(new Predicate(comparisonOperator, connectedOn, null));
            }
            else
            {
                if (!IsoTimestampPattern.IsMatch(tokens[index + 2]) ||
                    !DateTimeOffset.TryParse(tokens[index + 2], CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var sentAtUtc))
                {
                    throw new InvalidOperationException($"LinkedIn filter timestamp '{tokens[index + 2]}' must be an ISO 8601 timestamp.");
                }

                predicates.Add(new Predicate(comparisonOperator, null, sentAtUtc.UtcDateTime));
            }
        }

        return new LinkedInImportFilter(resource, [.. predicates]);
    }

    /// <summary>
    /// Determines whether a LinkedIn snapshot satisfies every configured predicate.
    /// </summary>
    public bool Matches(JsonObject snapshot)
    {
        if (resource == LinkedInImportResource.Connections)
        {
            if (snapshot["Connected On"] is not JsonValue value || !value.TryGetValue<string>(out string? rawDate) ||
                !DateOnly.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var connectedOn))
            {
                return false;
            }

            return predicates.All(predicate => Compare(connectedOn, predicate.DateOnlyValue!.Value, predicate.Operator));
        }

        if (snapshot["DATE"] is not JsonValue dateValue || !dateValue.TryGetValue<string>(out string? rawTimestamp) ||
            !TryParseMessageTimestampUtc(rawTimestamp, out var timestampUtc))
        {
            return false;
        }

        return predicates.All(predicate => Compare(timestampUtc, predicate.TimestampValue!.Value, predicate.Operator));
    }

    /// <summary>
    /// Parses a LinkedIn inbox source timestamp as UTC.
    /// </summary>
    public static bool TryParseMessageTimestampUtc(string? raw, out DateTime timestampUtc)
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

    private static bool TryParseOperator(string value, out ComparisonOperator comparisonOperator)
    {
        comparisonOperator = value.ToLowerInvariant() switch
        {
            "gt" => ComparisonOperator.GreaterThan,
            "lt" => ComparisonOperator.LessThan,
            "ge" => ComparisonOperator.GreaterThanOrEqual,
            "le" => ComparisonOperator.LessThanOrEqual,
            "eq" => ComparisonOperator.Equal,
            _ => (ComparisonOperator)(-1),
        };
        return Enum.IsDefined(comparisonOperator);
    }

    private static bool Compare(DateOnly actual, DateOnly expected, ComparisonOperator comparisonOperator) =>
        comparisonOperator switch
        {
            ComparisonOperator.GreaterThan => actual > expected,
            ComparisonOperator.LessThan => actual < expected,
            ComparisonOperator.GreaterThanOrEqual => actual >= expected,
            ComparisonOperator.LessThanOrEqual => actual <= expected,
            ComparisonOperator.Equal => actual == expected,
            _ => throw new InvalidOperationException($"Unsupported comparison operator '{comparisonOperator}'."),
        };

    private static bool Compare(DateTime actualUtc, DateTime expectedUtc, ComparisonOperator comparisonOperator) =>
        comparisonOperator switch
        {
            ComparisonOperator.GreaterThan => actualUtc > expectedUtc,
            ComparisonOperator.LessThan => actualUtc < expectedUtc,
            ComparisonOperator.GreaterThanOrEqual => actualUtc >= expectedUtc,
            ComparisonOperator.LessThanOrEqual => actualUtc <= expectedUtc,
            ComparisonOperator.Equal => actualUtc == expectedUtc,
            _ => throw new InvalidOperationException($"Unsupported comparison operator '{comparisonOperator}'."),
        };

    private static InvalidOperationException CreateInvalidFilterException(LinkedInImportResource resource)
    {
        string property = resource == LinkedInImportResource.Inbox ? MessagePropertyName : ConnectionPropertyName;
        string format = resource == LinkedInImportResource.Inbox ? "<ISO-8601 timestamp>" : "<yyyy-MM-dd date>";
        return new InvalidOperationException(
            $"LinkedIn {resource} filters support only '{property} gt|lt|ge|le|eq {format}' predicates joined by 'and'.");
    }

    private enum ComparisonOperator
    {
        GreaterThan,
        LessThan,
        GreaterThanOrEqual,
        LessThanOrEqual,
        Equal,
    }

    private readonly record struct Predicate(ComparisonOperator Operator, DateOnly? DateOnlyValue, DateTime? TimestampValue);
}
