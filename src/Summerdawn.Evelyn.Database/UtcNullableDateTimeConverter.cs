using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Normalizes nullable EF Core <see cref="DateTime"/> values to UTC when writing to and reading from SQLite.
/// </summary>
public sealed class UtcNullableDateTimeConverter()
    : ValueConverter<DateTime?, DateTime?>(
        value => NormalizeUtc(value),
        value => NormalizeUtc(value))
{
    private static DateTime? NormalizeUtc(DateTime? value) =>
        value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
}
