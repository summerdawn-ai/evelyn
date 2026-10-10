using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages pipeline worker settings.
/// </summary>
[CliCommand(Name = "pipeline", Description = "Manage pipeline settings.", Children = [typeof(ShowCommand), typeof(UpdateCommand)])]
internal sealed class ConfigPipelineCommand
{
    /// <summary>
    /// Shows pipeline configuration command help.
    /// </summary>
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "show", Description = "Show persisted pipeline settings.")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, cancellationToken) => handler.ShowPipelineAsync(path, cancellationToken));
    }

    [CliCommand(Name = "update", Description = "Update pipeline settings.")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the maximum number of workers per parallel pipeline stage.
        /// </summary>
        [CliOption(Required = true, Description = "Maximum number of concurrent workers per parallel pipeline stage.",
            ValidationPattern = @"^[1-9][0-9]*$", ValidationMessage = "Specify a positive value.")]
        public int MaxConcurrentWorkers { get; set; }

        public Task RunAsync(CliContext context) =>
            RunAsync(context, (handler, path, cancellationToken) => handler.UpdatePipelineAsync(path, MaxConcurrentWorkers, cancellationToken));
    }
}
