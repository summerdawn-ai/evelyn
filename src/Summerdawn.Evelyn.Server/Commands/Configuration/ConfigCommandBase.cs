using DotMake.CommandLine;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Provides service-provider creation for configuration commands.
/// </summary>
internal abstract class ConfigCommandBase : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the single settings file to read or modify.
    /// </summary>
    [CliOption(Required = false, Description = "Settings file to read or modify [default: local application-data appsettings.json]")]
    public new string? Settings { get; set; }

    /// <summary>
    /// Resolves the one settings file that a configuration mutation may modify.
    /// </summary>
    protected string GetSettingsPath()
    {
        return Settings is not null
            ? Path.GetFullPath(Settings)
            : Path.Combine(EvelynSection.DefaultDataDirectory, "appsettings.json");
    }

    /// <summary>
    /// Builds the configuration command handler.
    /// </summary>
    protected async Task<int> RunAsync(CliContext context, Func<ConfigCommandHandler, string, CancellationToken, Task> action)
    {
        string settingsPath = GetSettingsPath();
        await using var provider = ServiceProviderFactory.BuildForSetup(
            Settings is null ? [] : [Settings],
            NoDefaultSettings,
            Verbose);
        try
        {
            await action(provider.GetRequiredService<ConfigCommandHandler>(), settingsPath, context.CancellationToken);
            return 0;
        }
        catch (CommandValidationException exception)
        {
            return context.ReportValidationError(exception);
        }
    }
}
