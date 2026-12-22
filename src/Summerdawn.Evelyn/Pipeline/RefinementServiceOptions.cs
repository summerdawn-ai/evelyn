namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Represents bounded-concurrency settings for refinement.
/// </summary>
public sealed class RefinementServiceOptions
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent refinement workers.
    /// </summary>
    public int? MaxConcurrentWorkers { get; set; }
}
