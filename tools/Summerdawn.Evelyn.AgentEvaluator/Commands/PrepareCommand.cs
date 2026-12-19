using DotMake.CommandLine;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Prepare editable prompts from a fictional scenario offline.
/// </summary>
[CliCommand(Name = "prepare", Description = "Prepare editable prompts from a fictional scenario offline")]
internal sealed class PrepareCommand : EvaluatorCommandBase
{
    /// <summary>
    /// Gets or sets scenario JSON file.
    /// </summary>
    [CliArgument(Required = true, Description = "Scenario JSON file")]
    public required string Scenario { get; set; }

    /// <summary>
    /// Gets or sets case IDs to prepare (default: all).
    /// </summary>
    [CliOption(Required = false, Description = "Case IDs to prepare (default: all)",
        AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
    public string[] Case { get; set; } = [];

    /// <summary>
    /// Gets or sets new prepared file (default: inputs.json).
    /// </summary>
    [CliOption(Required = false, Description = "New prepared file (default: inputs.json)")]
    public string? Output { get; set; }

    /// <summary>
    /// Gets or sets provider override.
    /// </summary>
    [CliOption(Required = false, Description = "Provider override")]
    public string? Provider { get; set; }

    /// <summary>
    /// Gets or sets deployment override.
    /// </summary>
    [CliOption(Required = false, Description = "Deployment override")]
    public string? Model { get; set; }

    /// <summary>
    /// Executes the command with the CLI cancellation token.
    /// </summary>
    public Task<int> RunAsync(CliContext context) => PrepareCommandHandler.RunAsync(this, context.CancellationToken);
}
