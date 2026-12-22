namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the pipeline configuration section.
/// </summary>
public sealed class PipelineSection
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent refinement workers.
    /// </summary>
    public int? MaxConcurrentWorkers { get; set; }

    /// <summary>
    /// Gets or sets the full rollup interval in days, or zero to always include full history.
    /// </summary>
    public int? FullRollupIntervalDays { get; set; }
}
