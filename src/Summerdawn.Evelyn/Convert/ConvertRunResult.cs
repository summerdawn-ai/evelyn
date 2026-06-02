namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents the result of a full stage-two conversion run.
/// </summary>
public sealed record ConvertRunResult(
    int ContactCount,
    int ContactIdentityCount,
    int InteractionCount,
    IReadOnlyDictionary<string, int> Stats);
