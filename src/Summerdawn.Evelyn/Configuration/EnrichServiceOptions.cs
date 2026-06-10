namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents bounded-concurrency settings for stage-three enrichment.
/// </summary>
public sealed class EnrichServiceOptions
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent enrichment workers.
    /// Defaults to six workers as a conservative paid-key baseline for overlapping
    /// multi-second agent requests without immediately pushing into aggressive throttling.
    /// </summary>
    public int MaxConcurrentWorkers { get; set; } = 6;
}
