using System.Text.Json;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Represents a command result that passes pre-serialized JSON through unchanged in both text and JSON output modes.
/// Used for commands whose output is inherently a JSON object (e.g. load-linkedin-profile).
/// </summary>
internal sealed class JsonPassthroughCommandResult(string json) : CommandResultBase
{
    // The result is already serialized JSON; the dictionary form is unused because both display modes
    // override the base implementation and return the raw JSON string directly.
    internal override IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>();

    internal override IEnumerable<string> ToDisplayLines() => [json];

    internal override string ToJsonString(JsonSerializerOptions options) => json;
}
