namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Represents the result of a query command, preserving the colon-separated display format for the answer.
/// </summary>
internal sealed class QueryCommandResult(string? answer, string? conversationId) : CommandResultBase
{
    internal override IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>
    {
        ["answer"] = answer,
        ["conversation_id"] = conversationId,
    };

    internal override IEnumerable<string> ToDisplayLines() =>
        [$"answer: \"{answer}\"", $"conversation_id: {conversationId}"];
}
