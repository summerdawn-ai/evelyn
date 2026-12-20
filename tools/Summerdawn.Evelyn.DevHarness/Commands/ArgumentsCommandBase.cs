using DotMake.CommandLine;

using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.DevHarness.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness.Commands;

/// <summary>
/// Binds shared DevHarness options and forwards raw arguments to a command action.
/// </summary>
internal abstract class ArgumentsCommandBase(Func<CommandHandler, string[], CancellationToken, Task> action, bool disableLogging = false)
{
    /// <summary>
    /// Gets or sets the raw arguments passed to the development command.
    /// </summary>
    [CliOption(Required = false, Description = "Pass command values after --arguments in the order shown in the command's Args description", AllowMultipleArgumentsPerToken = true)]
    public string[] Arguments { get; set; } = [];

    /// <summary>
    /// Gets or sets additional settings files to load.
    /// </summary>
    [CliOption(Required = false, Description = "Additional settings files", AllowMultipleArgumentsPerToken = true)]
    public string[] Settings { get; set; } = [];

    /// <summary>
    /// Gets or sets whether embedded default settings are skipped.
    /// </summary>
    [CliOption(Required = false, Description = "Skip loading embedded default settings")]
    public bool NoDefaultSettings { get; set; }

    /// <summary>
    /// Gets or sets whether verbose logging is enabled.
    /// </summary>
    [CliOption(Required = false, Description = "Enable verbose logging")]
    public bool Verbose { get; set; }

    /// <summary>
    /// Builds the command services and invokes the configured raw-argument action.
    /// </summary>
    public async Task RunAsync(CliContext context)
    {
        await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose, disableLogging);
        await action(provider.GetRequiredService<CommandHandler>(), Arguments, context.CancellationToken);
    }
}
