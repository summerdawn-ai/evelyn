using System.Globalization;
using System.Text;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Appends consistently formatted optional values to prompt text.
/// </summary>
internal static class PromptBuilderExtensions
{
    /// <summary>
    /// Appends a labeled string when it contains non-whitespace content.
    /// </summary>
    internal static void AppendIfPresent(this StringBuilder builder, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.AppendLine($"{label}: {value.Trim()}");
        }
    }

    /// <summary>
    /// Appends a labeled UTC timestamp using the specified invariant format.
    /// </summary>
    internal static void AppendIfPresent(this StringBuilder builder, string label, DateTime? value, string format)
    {
        if (value is not null)
        {
            builder.AppendLine($"{label}: {value.Value.ToString(format, CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    /// Appends a labeled date using the specified invariant format.
    /// </summary>
    internal static void AppendIfPresent(this StringBuilder builder, string label, DateOnly? value, string format)
    {
        if (value is not null)
        {
            builder.AppendLine($"{label}: {value.Value.ToString(format, CultureInfo.InvariantCulture)}");
        }
    }
}
