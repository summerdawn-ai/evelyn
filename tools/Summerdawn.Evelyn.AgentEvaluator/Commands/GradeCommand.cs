using DotMake.CommandLine;

namespace Summerdawn.Evelyn.AgentEvaluator.Commands;

/// <summary>
/// Grade saved results together using a model.
/// </summary>
[CliCommand(Name = "grade", Description = "Grade saved results together using a model")]
internal sealed class GradeCommand : EvaluatorCommandBase
{
    /// <summary>
    /// Gets or sets result files or glob patterns.
    /// </summary>
    [CliArgument(Required = true, Description = "Result files or glob patterns", Arity = CliArgumentArity.OneOrMore)]
    public required string[] Results { get; set; }

    /// <summary>
    /// Gets or sets markdown rubric (default: Resources/Rubrics/quality.md beside the executable).
    /// </summary>
    [CliOption(Required = false, Description = "Markdown rubric (default: Resources/Rubrics/quality.md beside the executable)")]
    public string? Rubric { get; set; }

    /// <summary>
    /// Gets or sets judge provider (default: interactive provider).
    /// </summary>
    [CliOption(Required = false, Description = "Judge provider (default: interactive provider)")]
    public string? Provider { get; set; }

    /// <summary>
    /// Gets or sets judge model (default: interactive model).
    /// </summary>
    [CliOption(Required = false, Description = "Judge model (default: interactive model)")]
    public string? Model { get; set; }

    /// <summary>
    /// Gets or sets new grade file (default: timestamped file in Grades).
    /// </summary>
    [CliOption(Required = false, Description = "New grade file (default: timestamped file in Grades)")]
    public string? Output { get; set; }

    /// <summary>
    /// Executes the command with the CLI cancellation token.
    /// </summary>
    public Task<int> RunAsync(CliContext context) => GradeCommandHandler.RunAsync(this, context.CancellationToken);
}
