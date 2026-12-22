namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents settings for selecting contact rollup history.
/// </summary>
public sealed class ContactPromptBuilderOptions
{
    /// <summary>
    /// Gets or sets the full rollup interval in days, or zero to always include full history.
    /// </summary>
    public int FullRollupIntervalDays { get; set; } = 7;
}
