using System.Text.Json;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Provides JSON parsing helpers shared across conversion and refinement.
/// </summary>
internal static class JsonHelper
{
    /// <summary>
    /// Parses a JSON string array and returns distinct non-empty normalized entries.
    /// </summary>
    public static string[] ParseAndCleanStringArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) is { Length: > 0 } values
                ? values
                    .Select(NormalizeWhitespace)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
