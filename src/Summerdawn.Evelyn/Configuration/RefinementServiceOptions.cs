namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents bounded-concurrency settings for refinement.
/// </summary>
public sealed class RefinementServiceOptions
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent refinement workers.
    /// Defaults to fifty workers so an isolated refinement pass can fill the provider-level
    /// session pool; the configured provider gate remains the global concurrency authority.
    /// </summary>
    public int MaxConcurrentWorkers { get; set; } = 50;
}
