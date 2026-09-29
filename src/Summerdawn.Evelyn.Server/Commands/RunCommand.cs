using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Serves the API and dashboard while continuously running the pipeline.
/// </summary>
[CliCommand(Name = "run", Description = "Serve all surfaces and run the pipeline continuously.")]
internal sealed class RunCommand : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the port used by the hosted API and dashboard.
    /// </summary>
    [CliOption(Required = false, Description = "Port to listen on. If omitted, starts at 5002 and tries subsequent ports.")]
    public int? Port { get; set; }

    /// <summary>
    /// Gets or sets the interval between pipeline cycles.
    /// </summary>
    [CliOption(Required = false, Description = "Repeat interval for the pipeline, such as PT15M, PT1H, or PT30S.",
        ValidationPattern = @"(?i)^PT[1-9][0-9]*[SMH]$", ValidationMessage = "Use PT<n>S, PT<n>M, or PT<n>H.")]
    public string Interval { get; set; } = IntervalParser.DefaultValue;

    /// <summary>
    /// Starts the web surfaces and continuously runs the configured pipeline.
    /// </summary>
    public Task RunAsync(CliContext context) =>
        RunCommandHandler.RunAsync(Port, IntervalParser.Parse(Interval), Settings, NoDefaultSettings, Verbose, context.CancellationToken);
}
