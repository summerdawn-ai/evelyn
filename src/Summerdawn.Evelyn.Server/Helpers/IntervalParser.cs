namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Parses the compact ISO 8601 interval values used by long-running CLI commands.
/// </summary>
internal static class IntervalParser
{
    internal const string DefaultValue = "PT15M";

    /// <summary>
    /// Parses a supported seconds-, minutes-, or hours-based interval.
    /// </summary>
    /// <param name="value">The interval in the form <c>PT&lt;n&gt;S</c>, <c>PT&lt;n&gt;M</c>, or <c>PT&lt;n&gt;H</c>.</param>
    /// <returns>The parsed interval.</returns>
    /// <exception cref="FormatException">The value is not a supported positive interval.</exception>
    public static TimeSpan Parse(string value)
    {
        if (value.StartsWith("PT", StringComparison.OrdinalIgnoreCase) && value.Length >= 4
            && int.TryParse(value[2..^1], out int amount) && amount > 0)
        {
            return char.ToUpperInvariant(value[^1]) switch
            {
                'S' => TimeSpan.FromSeconds(amount),
                'M' => TimeSpan.FromMinutes(amount),
                'H' => TimeSpan.FromHours(amount),
                _ => throw new FormatException($"Unsupported interval '{value}'. Use PT<n>S, PT<n>M, or PT<n>H."),
            };
        }

        throw new FormatException($"Cannot parse interval '{value}'. Use PT<n>S, PT<n>M, or PT<n>H.");
    }
}
