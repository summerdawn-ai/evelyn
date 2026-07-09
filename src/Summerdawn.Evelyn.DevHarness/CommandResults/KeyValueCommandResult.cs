namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Represents a generic command result composed of key/value pairs, producing <c>key=value</c> display lines.
/// </summary>
internal sealed class KeyValueCommandResult(IReadOnlyDictionary<string, object?> values) : CommandResultBase
{
    internal override IReadOnlyDictionary<string, object?> ToDictionary() => values;
}
