namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Represents the result of a full stage-two conversion run.
/// </summary>
public sealed record ConversionResult(int ContactCount, int ContactIdentityCount, int InteractionCount, IReadOnlyDictionary<string, int> Stats);
