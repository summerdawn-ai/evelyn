using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides string normalization helpers shared across the core library.
/// </summary>
internal static class StringHelper
{
    /// <summary>
    /// Collapses repeated whitespace and trims the result for stable text comparisons.
    /// </summary>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? NormalizeWhitespace(string? value) =>
        value is null ? null : Regex.Replace(value, @"\s+", " ").Trim();
}
