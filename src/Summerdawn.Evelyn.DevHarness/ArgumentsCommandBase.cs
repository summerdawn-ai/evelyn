using DotMake.CommandLine;

using Microsoft.Extensions.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Binds shared DevHarness options and forwards raw arguments to a command action.
/// </summary>
internal abstract class ArgumentsCommandBase(Func<CommandHandler, string[], CancellationToken, Task> action, bool disableLogging = false)
{
    /// <summary>
    /// Gets or sets the raw arguments passed to the development command.
    /// </summary>
    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Pass command values after --arguments in the order shown in the command's Args description.")]
    public string[] Arguments { get; set; } = [];

    /// <summary>
    /// Gets or sets additional settings files to load.
    /// </summary>
    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Additional settings files.")]
    public string[] Settings { get; set; } = [];

    /// <summary>
    /// Gets or sets whether embedded default settings are skipped.
    /// </summary>
    [CliOption(Description = "Skip loading embedded default settings.")]
    public bool NoDefaultSettings { get; set; }

    /// <summary>
    /// Gets or sets whether verbose logging is enabled.
    /// </summary>
    [CliOption(Description = "Enable verbose logging.")]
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
