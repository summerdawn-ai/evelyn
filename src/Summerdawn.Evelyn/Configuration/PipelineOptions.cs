namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents bounded-concurrency settings for refinement.
/// </summary>
public sealed class PipelineOptions
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent refinement workers.
    /// </summary>
    public int? MaxConcurrentWorkers { get; set; }
}
