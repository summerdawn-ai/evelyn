using System.Globalization;

using Summerdawn.Evelyn.Database;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides date-time parsing helpers for UTC-like source timestamps.
/// </summary>
public static class DateTimeExtensions
{
    extension(DateTime)
    {
        /// <summary>
        /// Parses loose UTC-like timestamps used throughout the raw exports and normalizes them to UTC.
        /// </summary>
        public static DateTime? ParseUtcish(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
                ? UtcDateTimeConverter.NormalizeUtc(parsed)
                : null;
        }

        /// <summary>
        /// Normalizes an existing timestamp value to UTC.
        /// </summary>
        public static DateTime? ParseUtcish(DateTime? value) =>
            value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
    }

    extension(DateTime? utcDateTime)
    {
        /// <summary>
        /// Truncates a parsed UTC timestamp to UTC midnight.
        /// </summary>
        public DateTime? ToMidnight() =>
            utcDateTime is null
                ? null
                : UtcDateTimeConverter.NormalizeUtc(utcDateTime.Value).Date;
    }
}
