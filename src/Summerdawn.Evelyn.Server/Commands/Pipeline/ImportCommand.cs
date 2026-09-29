using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Imports and converts configured source data repeatedly or for one cycle on request.
/// </summary>
[CliCommand(Name = "import", Description = "Import and convert source data.")]
internal sealed class ImportCommand : PipelineCommandBase
{
    /// <summary>
    /// Gets or sets whether the command imports all matching source data without an incremental baseline.
    /// </summary>
    [CliOption(Required = false, Description = "Run one full cycle without an incremental baseline.", Group = "PipelineSchedule")]
    public bool Full { get; set; }

    /// <summary>
    /// Gets or sets the connector whose data is imported.
    /// </summary>
    [CliOption(Required = false, Description = "Connector to import. If omitted, imports all configured connectors.",
        AllowedValues = ["Microsoft", "LinkedIn"])]
    public string? Connector { get; set; }

    /// <summary>
    /// Runs configured imports and conversions once or repeatedly.
    /// </summary>
    public Task RunAsync(CliContext context) => RunAsync(context, (handler, cancellationToken) =>
    {
        var interval = Full ? null : GetRepeatInterval();
        return Connector?.Trim().ToLowerInvariant() switch
        {
            null => handler.RunImportAsync(interval, Full, cancellationToken),
            "microsoft" => handler.RunMicrosoftImportAsync(interval, Full, cancellationToken),
            "linkedin" => handler.RunLinkedInImportAsync(interval, Full, cancellationToken),
            _ => throw new ArgumentException("Connector must be Microsoft or LinkedIn.", nameof(Connector)),
        };
    });
}
