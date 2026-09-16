using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides configuration options shared by Server commands.
/// </summary>
internal abstract class ServerCommandBase
{
    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Additional settings files, applied in argument order.")]
    public string[] Settings { get; set; } = [];

    [CliOption(Description = "Skip loading the embedded default settings.")]
    public bool NoDefaultSettings { get; set; }

    [CliOption(Description = "Enable verbose logging.")]
    public bool Verbose { get; set; }
}
