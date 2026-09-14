using DotMake.CommandLine;

using Microsoft.Extensions.DependencyInjection;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Binds shared DevHarness options and forwards raw arguments to a command action.
/// </summary>
internal abstract class ArgumentsCommandBase(Func<CommandHandler, string[], CancellationToken, Task> action, bool disableLogging = false)
{
    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Raw command arguments.")]
    public string[] Arguments { get; set; } = [];

    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Additional settings files.")]
    public string[] Settings { get; set; } = [];

    [CliOption(Description = "Skip loading embedded default settings.")]
    public bool NoDefaultSettings { get; set; }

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
