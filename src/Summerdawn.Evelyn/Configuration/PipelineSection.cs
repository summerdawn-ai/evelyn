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
}
