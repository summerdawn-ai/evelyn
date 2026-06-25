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
}
