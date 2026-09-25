using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Imports and converts configured source data repeatedly or for one cycle on request.
/// </summary>
[CliCommand(Name = "import", Description = "Import and convert source data.")]
internal sealed class ImportCommand : PipelineCommandBase
{
    /// <summary>
    /// Gets or sets the connector whose data is imported.
    /// </summary>
    [CliOption(Description = "Connector to import. If omitted, imports all configured connectors.",
        AllowedValues = ["Microsoft", "LinkedIn"], Required = false)]
    public string? Connector { get; set; }

    /// <summary>
    /// Runs configured imports and conversions once or repeatedly.
    /// </summary>
    public Task RunAsync(CliContext context) => RunAsync(context, (handler, cancellationToken) =>
    {
        var interval = GetRepeatInterval();
        return Connector?.Trim().ToLowerInvariant() switch
        {
            null => handler.RunImportAsync(interval, cancellationToken),
            "microsoft" => handler.RunMicrosoftImportAsync(interval, cancellationToken),
            "linkedin" => handler.RunLinkedInImportAsync(interval, cancellationToken),
            _ => throw new ArgumentException("Connector must be Microsoft or LinkedIn.", nameof(Connector)),
        };
    });
}
