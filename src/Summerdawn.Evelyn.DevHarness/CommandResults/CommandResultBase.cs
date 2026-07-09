using System.Text.Json;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Provides the common contract for all dev-harness command results.
/// </summary>
internal abstract class CommandResultBase
{
    /// <summary>Returns the result as a flat or nested dictionary of key/value pairs suitable for JSON serialization.</summary>
    internal abstract IReadOnlyDictionary<string, object?> ToDictionary();

    /// <summary>
    /// Returns the lines to write to the console in human-readable text mode.
    /// Defaults to <c>key=value</c> lines from <see cref="ToDictionary"/>.
    /// </summary>
    internal virtual IEnumerable<string> ToDisplayLines() =>
        ToDictionary().Select(static pair => $"{pair.Key}={pair.Value}");

    /// <summary>Serializes <see cref="ToDictionary"/> to a JSON string using the provided options.</summary>
    internal virtual string ToJsonString(JsonSerializerOptions options) =>
        JsonSerializer.Serialize(ToDictionary(), options);
}
