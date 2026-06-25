namespace Summerdawn.Evelyn;

/// <summary>
/// Provides date-time parsing helpers for UTC-like source timestamps.
/// </summary>
public static class DateTimeOffsetExtensions
{
    extension(DateTimeOffset)
    {
        /// <summary>
        /// Parses loose UTC-like timestamps used throughout the raw exports and normalizes them to UTC.
        /// </summary>
        public static DateTimeOffset? ParseUtcish(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return DateTimeOffset.TryParse(value.Replace("Z", "+00:00", StringComparison.Ordinal), out var parsed)
                ? parsed.ToUniversalTime()
                : null;
        }
    }

    extension(DateTimeOffset? dto)
    {
        /// <summary>
        /// Truncates a parsed timestamp to local midnight while preserving its offset.
        /// </summary>
        public DateTimeOffset? ToMidnight() =>
            dto is null
                ? null
                : new DateTimeOffset(dto.Value.Date, dto.Value.Offset);
    }
}
