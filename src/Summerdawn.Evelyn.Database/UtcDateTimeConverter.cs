using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Normalizes EF Core <see cref="DateTime"/> values to UTC when writing to and reading from SQLite.
/// </summary>
/// <remarks>
/// This converter is required because the database does not preserve <see cref="DateTime.Kind"/>. EF Core therefore
/// materializes stored UTC values as <see cref="DateTimeKind.Unspecified"/>, which <see cref="DateTime.ToUniversalTime"/>
/// would otherwise treat as local time.
/// </remarks>
internal sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => NormalizeUtc(value),
        value => NormalizeUtc(value))
{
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
