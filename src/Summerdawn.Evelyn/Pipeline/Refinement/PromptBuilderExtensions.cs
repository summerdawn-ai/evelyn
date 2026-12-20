using System.Globalization;
using System.Text;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Formats sections, lists and optional values in refinement prompts.
/// </summary>
internal static class PromptBuilderExtensions
{
    /// <summary>
    /// Appends a section heading separated from the preceding evidence by a blank line.
    /// </summary>
    internal static void AppendSection(this StringBuilder builder, string heading)
    {
        if (builder.Length > 0)
        {
            builder.AppendLine();
        }

        builder.AppendLine($"## {heading}");
        builder.AppendLine();
    }

    /// <summary>
    /// Appends the supplied values in order, distinguishing an empty list from an omitted property.
    /// </summary>
    internal static void AppendList(this StringBuilder builder, string label, IReadOnlyList<string> values)
    {
        if (values.Count == 0)
        {
            builder.AppendLine($"{label}: None.");
            return;
        }

        builder.AppendLine($"{label}:");
        foreach (string value in values)
        {
            builder.AppendLine($"- {value.ReplaceLineEndings(Environment.NewLine + "  ")}");
        }

        builder.AppendLine();
    }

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
