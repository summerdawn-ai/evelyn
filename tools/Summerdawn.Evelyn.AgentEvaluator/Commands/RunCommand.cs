using DotMake.CommandLine;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Run prepared cases against a provider and save one file per variant.
/// </summary>
[CliCommand(Name = "run", Description = "Run prepared cases against a provider and save one file per variant")]
internal sealed class RunCommand : EvaluatorCommandBase
{
    /// <summary>
    /// Gets or sets prepared JSON file.
    /// </summary>
    [CliArgument(Required = true, Description = "Prepared JSON file")]
    public required string Inputs { get; set; }

    /// <summary>
    /// Gets or sets variant patches or complete prepared files.
    /// </summary>
    [CliOption(Required = false, Description = "Variant patches or complete prepared files",
        AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
    public string[] Compare { get; set; } = [];

    /// <summary>
    /// Gets or sets whether to run only the variants.
    /// </summary>
    [CliOption(Required = false, Description = "Whether to run only the variants")]
    public bool NoBase { get; set; }

    /// <summary>
    /// Gets or sets number of executions per variant.
    /// </summary>
    [CliOption(Required = false, Description = "Number of executions per variant")]
    public int Repeat { get; set; } = 1;

    /// <summary>
    /// Gets or sets directory for result files (default: Results beside the prepared file).
    /// </summary>
    [CliOption(Required = false, Description = "Directory for result files (default: Results beside the prepared file)")]
    public string? OutputDirectory { get; set; }

    /// <summary>
    /// Executes the command with the CLI cancellation token.
    /// </summary>
    public Task<int> RunAsync(CliContext context) => RunCommandHandler.RunAsync(this, context.CancellationToken);
}
