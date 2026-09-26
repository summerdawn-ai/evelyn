using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Refines derived data repeatedly or for one pass on request.
/// </summary>
[CliCommand(Name = "refine", Description = "Refine derived data.")]
internal sealed class RefineCommand : PipelineCommandBase
{
    /// <summary>
    /// Runs the configured refinement steps.
    /// </summary>
    public Task RunAsync(CliContext context) =>
        RunAsync(context, (handler, cancellationToken) => handler.RunRefinementAsync(GetRepeatInterval(), cancellationToken));
}
