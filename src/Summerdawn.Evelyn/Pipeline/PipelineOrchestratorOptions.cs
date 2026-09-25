namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Specifies which configured connectors the pipeline orchestrator may run.
/// </summary>
public sealed class PipelineOrchestratorOptions
{
    /// <summary>
    /// Gets or sets whether Microsoft imports are available.
    /// </summary>
    public bool RunMicrosoft { get; set; }

    /// <summary>
    /// Gets or sets whether LinkedIn imports are available.
    /// </summary>
    public bool RunLinkedIn { get; set; }
}
