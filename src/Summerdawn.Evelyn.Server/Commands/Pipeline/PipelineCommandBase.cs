using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Provides shared execution and scheduling options for pipeline commands.
/// </summary>
internal abstract class PipelineCommandBase : ServerCommandBase
{
    /// <summary>
    /// Gets or sets whether the command runs a single cycle.
    /// </summary>
    [CliOption(Required = false, Description = "Run one cycle and exit instead of repeating.", Group = "PipelineSchedule")]
    public bool Once { get; set; }

    /// <summary>
    /// Gets or sets the interval between pipeline cycles.
    /// </summary>
    [CliOption(Required = false, Description = "Interval to wait between each cycle.", Group = "PipelineSchedule",
        ValidationPattern = @"(?i)^PT[1-9][0-9]*[SMH]$", ValidationMessage = "Use PT<n>S, PT<n>M, or PT<n>H.")]
    public string Interval { get; set; } = IntervalParser.DefaultValue;

    /// <summary>
    /// Gets the requested repeat interval, or null when one cycle was requested.
    /// </summary>
    protected TimeSpan? GetRepeatInterval() => Once ? null : IntervalParser.Parse(Interval ?? IntervalParser.DefaultValue);

    /// <summary>
    /// Runs a pipeline operation using the configured services and cancellation token.
    /// </summary>
    protected async Task RunAsync(CliContext context, Func<PipelineCommandHandler, CancellationToken, Task> action)
    {
        await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
        await action(provider.GetRequiredService<PipelineCommandHandler>(), context.CancellationToken);
    }
}
