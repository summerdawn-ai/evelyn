namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Represents a command result that displays a single text line and exposes separate key/value pairs for JSON output.
/// Used for commands that produce a human-readable message whose structured JSON representation differs from the prose text.
/// </summary>
internal sealed class TextCommandResult(string displayText, IReadOnlyDictionary<string, object?> jsonValues) : CommandResultBase
{
    internal override IReadOnlyDictionary<string, object?> ToDictionary() => jsonValues;
    internal override IEnumerable<string> ToDisplayLines() => [displayText];
}
