using DotMake.CommandLine;

using Summerdawn.Evelyn.Server.Commands;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Initializes a local Evelyn data directory.
/// </summary>
[CliCommand(Name = "init", Description = "Initialize Evelyn settings and data.")]
internal sealed class InitCommand : ServerCommandBase
{
    /// <summary>
    /// Gets or sets the directory for new Evelyn settings and databases.
    /// </summary>
    [CliOption(Name = "directory", Required = false, Description = "Directory in which to create Evelyn data. Defaults to the local application-data directory.")]
    public string? Directory { get; set; }

    /// <summary>
    /// Gets or sets settings files to load during initialization without using local application-data settings.
    /// </summary>
    [CliOption(AllowMultipleArgumentsPerToken = true, Description = "Settings files, applied in argument order. Should not be needed for init.")]
    public new string[] Settings { get; set; } = [];

    /// <summary>
    /// Initializes missing local runtime files without overwriting existing files.
    /// </summary>
    public async Task RunAsync(CliContext context)
    {
        await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose, noApplicationDataSettings: true);
        await provider.GetRequiredService<InitCommandHandler>().InitializeAsync(Directory, context.CancellationToken);
    }
}
