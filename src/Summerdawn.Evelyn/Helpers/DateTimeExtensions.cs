namespace Summerdawn.Evelyn;

/// <summary>
/// Provides extension methods for <see cref="DateTime"/>.
/// </summary>
public static class DateTimeExtensions
{
    extension(DateTime)
    {
        /// <summary>
        /// Parses a timestamp and normalizes the result to UTC.
        /// </summary>
        /// <remarks>
        /// Needed because <c>DateTime.Parse</c> does not always produce a UTC result even when the input is a UTC timestamp.
        /// </remarks>
        public static DateTime ParseAsUtc(string value)
        {
            var parsed = DateTime.Parse(value);

            return parsed.Kind switch
            {
                DateTimeKind.Utc => parsed,
                DateTimeKind.Local => parsed.ToUniversalTime(),
                _ => DateTime.SpecifyKind(parsed, DateTimeKind.Utc),
            };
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
}