using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Normalizes EF Core <see cref="DateTime"/> values to UTC when writing to and reading from SQLite.
/// </summary>
public sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => NormalizeUtc(value),
        value => NormalizeUtc(value))
{
    /// <summary>
    /// Normalizes a date/time value to UTC.
    /// </summary>
    public static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
}
