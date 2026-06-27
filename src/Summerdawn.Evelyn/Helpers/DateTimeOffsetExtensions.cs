namespace Summerdawn.Evelyn;

/// <summary>
/// Provides extension methods for <see cref="DateTime"/>.
/// </summary>
public static class DateTimeOffsetExtensions
{
    extension(DateTime)
    {
        /// <summary>
        /// Normalizes a date/time value to UTC.
        /// </summary>
        public static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };

        /// <summary>
        /// Parses a timestamp and normalizes the result to UTC.
        /// </summary>
        /// <remarks>
        /// Needed because <c>DateTime.Parse</c> does not always produce a UTC result even when the input is a UTC timestamp.
        /// </remarks>
        public static DateTime ParseAsUtc(string value)
        {
            return NormalizeToUtc(DateTime.Parse(value));
        }

        /// <summary>
        /// Parses a nullable timestamp.
        /// </summary>
        /// <remarks>
        /// Syntactic sugar for <c>value is null ? null : DateTime.Parse(value)</c>.
        /// </remarks>
        public static DateTime? ParseNullable(string? value) => value is null ? null : DateTime.Parse(value);

        /// <summary>
        /// Parses a nullable timestamp and normalizes the result to UTC.
        /// </summary>
        /// <remarks>
        /// Syntactic sugar for <c>value is null ? null : DateTime.ParseAsUtc(value)</c>.
        /// </remarks>
        public static DateTime? ParseNullableAsUtc(string? value) => value is null ? null : ParseAsUtc(value);
    }

    /// <summary>
    /// Tries to parse a timestamp and normalizes the result to UTC.
    /// </summary>
    public static DateTime? TryParseAsUtc(this string? value) => DateTime.TryParse(value, out var parsed) ? NormalizeToUtc(parsed) : null;
}