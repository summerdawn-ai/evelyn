using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Provides configuration options shared by Server commands.
/// </summary>
internal abstract class ServerCommandBase
{
    /// <summary>
    /// Gets or sets settings file paths, applied in argument order instead of the local application-data settings file.
    /// </summary>
    [CliOption(Required = false, Description = "Settings files, applied in argument order. Defaults to the local application-data appsettings.json.",
        AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
    public string[] Settings { get; set; } = [];

    /// <summary>
    /// Gets or sets whether embedded default settings are skipped.
    /// </summary>
    [CliOption(Required = false, Description = "Skip loading the embedded default settings.")]
    public bool NoDefaultSettings { get; set; }

    /// <summary>
    /// Gets or sets whether verbose logging is enabled.
    /// </summary>
    [CliOption(Required = false, Description = "Enable verbose logging.")]
    public bool Verbose { get; set; }
}
