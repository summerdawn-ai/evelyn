namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Represents the result of a full conversion run.
/// </summary>
public sealed record ConversionResult(int ContactCount, int ContactIdentityCount, int InteractionCount, IReadOnlyDictionary<string, int> Stats);
