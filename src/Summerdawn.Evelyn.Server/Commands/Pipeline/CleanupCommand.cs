using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Removes raw payloads no longer needed for refinement.
/// </summary>
[CliCommand(Name = "cleanup", Description = "Clean up unneeded raw source data")]
internal sealed class CleanupCommand : PipelineCommandBase
{
    /// <summary>
    /// Gets or sets whether to discard even unconverted and pending data in a single pass.
    /// </summary>
    [CliOption(Required = false, Description = "Discard all selected raw data and exit, even if pending work is lost and a full reimport is needed")]
    public bool Force { get; set; }

    /// <summary>
    /// Gets or sets the connector whose stored data is considered for cleanup.
    /// </summary>
    [CliOption(Required = false, Description = "Connector to clean up [default: all stored data, including disabled connectors]",
        AllowedValues = ["Microsoft", "LinkedIn"])]
    public string? Connector { get; set; }

    internal override TimeSpan? GetRepeatInterval() => Force || Once ? null : IntervalParser.Parse(Interval ?? "PT24H");

    /// <summary>
    /// Runs cleanup once or periodically without requiring an active connector.
    /// </summary>
    public async Task<int> RunAsync(CliContext context)
    {
        if (Force && Interval is not null)
        {
            return context.ReportValidationError(new CommandValidationException("Option '--force' cannot be combined with '--interval'."));
        }

        string? connector = Connector?.Trim().ToLowerInvariant() switch
        {
            null => null,
            "microsoft" => "Microsoft",
            "linkedin" => "LinkedIn",
            _ => throw new ArgumentException("Connector must be Microsoft or LinkedIn.", nameof(Connector)),
        };
        await RunAsync(context, (handler, cancellationToken) => handler.RunCleanupAsync(connector, GetRepeatInterval(), Force, cancellationToken));
        return 0;
    }
}
