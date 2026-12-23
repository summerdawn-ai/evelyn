using Summerdawn.Evelyn.Pipeline;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Runs pipeline operations requested by Server commands.
/// </summary>
internal sealed class PipelineCommandHandler(PipelineOrchestrator orchestrator)
{
    /// <summary>
    /// Runs import and conversion workers once or periodically.
    /// </summary>
    internal Task RunImportAsync(TimeSpan? interval, bool full, CancellationToken cancellationToken) =>
        orchestrator.RunImportAsync(interval, full, cancellationToken);

    /// <summary>
    /// Runs Microsoft imports and conversions once or periodically.
    /// </summary>
    internal Task RunMicrosoftImportAsync(TimeSpan? interval, bool full, CancellationToken cancellationToken) =>
        orchestrator.RunMicrosoftImportAsync(interval, full, cancellationToken);

    /// <summary>
    /// Runs LinkedIn imports and conversions once or periodically.
    /// </summary>
    internal Task RunLinkedInImportAsync(TimeSpan? interval, bool full, CancellationToken cancellationToken) =>
        orchestrator.RunLinkedInImportAsync(interval, full, cancellationToken);

    /// <summary>
    /// Runs refinement workers once or periodically.
    /// </summary>
    internal Task RunRefinementAsync(TimeSpan? interval, CancellationToken cancellationToken) =>
        orchestrator.RunRefinementAsync(interval, cancellationToken);

    /// <summary>
    /// Runs cleanup for all stored resources or a single connector.
    /// </summary>
    internal Task RunCleanupAsync(string? connector, TimeSpan? interval, bool force, CancellationToken cancellationToken) =>
        orchestrator.RunCleanupAsync(connector, interval, force, cancellationToken);
}
