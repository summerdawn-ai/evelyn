using DotMake.CommandLine;

using Microsoft.Extensions.Configuration;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Uses the same settings precedence as the Server CLI.
/// </summary>
internal abstract class EvaluatorCommandBase
{
    /// <summary>
    /// Gets or sets the settings files to load instead of the installed settings.
    /// </summary>
    [CliOption(Required = false, Description = "Settings files, applied in argument order instead of AppData",
        AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
    public string[] Settings { get; set; } = [];

    /// <summary>
    /// Gets or sets whether embedded Server defaults are skipped.
    /// </summary>
    [CliOption(Required = false, Description = "Skip embedded Server settings")]
    public bool NoDefaultSettings { get; set; }

    /// <summary>
    /// Loads settings for provider selection only. Fixture services have a separate synthetic configuration.
    /// </summary>
    public ConfigurationRoot LoadSettings()
    {
        var configBuilder = new ConfigurationBuilder().SetBasePath(Directory.GetCurrentDirectory());

        // The evaluator starts with a fresh ConfigurationBuilder, so add default sources.
        configBuilder.AddJsonFile(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"), optional: true);
        configBuilder.AddEnvironmentVariables();

        configBuilder.AddEvelynSettings<ModelClients>(NoDefaultSettings, noApplicationDataSettings: false, Settings, verboseSettings: false);
        return (ConfigurationRoot)configBuilder.Build();
    }
}
