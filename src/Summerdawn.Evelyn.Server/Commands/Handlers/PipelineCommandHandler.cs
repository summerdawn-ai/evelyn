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
    internal Task RunImportAsync(TimeSpan? interval, CancellationToken cancellationToken) =>
        orchestrator.RunImportAsync(interval, cancellationToken);

    /// <summary>
    /// Runs Microsoft imports and conversions once or periodically.
    /// </summary>
    internal Task RunMicrosoftImportAsync(TimeSpan? interval, CancellationToken cancellationToken) =>
        orchestrator.RunMicrosoftImportAsync(interval, cancellationToken);

    /// <summary>
    /// Runs LinkedIn imports and conversions once or periodically.
    /// </summary>
    internal Task RunLinkedInImportAsync(TimeSpan? interval, CancellationToken cancellationToken) =>
        orchestrator.RunLinkedInImportAsync(interval, cancellationToken);

    /// <summary>
    /// Runs refinement workers once or periodically.
    /// </summary>
    internal Task RunRefinementAsync(TimeSpan? interval, CancellationToken cancellationToken) =>
        orchestrator.RunRefinementAsync(interval, cancellationToken);

    /// <summary>
    /// Runs configured import and refinement workers continuously.
    /// </summary>
    internal Task RunAsync(TimeSpan interval, CancellationToken cancellationToken) =>
        orchestrator.RunAsync(interval, cancellationToken);
}
