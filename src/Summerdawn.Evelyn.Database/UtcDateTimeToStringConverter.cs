using System.Globalization;

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Persists EF Core <see cref="DateTime"/> values as invariant UTC round-trip text in SQLite.
/// </summary>
/// <remarks>
/// Values are written in the .NET round-trip format <c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>, the same format the raw database
/// uses, so lexical ordering and comparisons stay correct across the databases. The converter is also required because
/// SQLite does not preserve <see cref="DateTime.Kind"/>; unspecified values are treated as UTC and local values are
/// converted to UTC.
/// </remarks>
internal sealed class UtcDateTimeToStringConverter()
    : ValueConverter<DateTime, string>(
        value => ToUtcString(value),
        value => FromUtcString(value))
{
    /// <summary>
    /// Formats a date/time value as UTC round-trip text.
    /// </summary>
    private static string ToUtcString(DateTime value) => NormalizeUtc(value).ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses stored text as UTC, treating text without an offset as UTC.
    /// </summary>
    private static DateTime FromUtcString(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    /// <summary>
    /// Normalizes a date/time value to UTC.
    /// </summary>
    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
}
