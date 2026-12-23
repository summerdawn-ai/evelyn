using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Dispatches provider imports that stream connector pages into the raw database.
/// </summary>
public sealed class ImportService(Func<MicrosoftImportWorker> microsoftWorkerFactory, Func<LinkedInImportWorker> linkedInWorkerFactory, ILogger<ImportService> logger)
{
    internal Task<Guid> ImportConfiguredMicrosoftAsync(MicrosoftResource resource, bool full, CancellationToken cancellationToken) =>
        microsoftWorkerFactory().RunConfiguredAsync(resource, full, cancellationToken);

    internal Task<Guid> ImportConfiguredLinkedInAsync(LinkedInResource resource, bool full, CancellationToken cancellationToken) =>
        linkedInWorkerFactory().RunConfiguredAsync(resource, full, cancellationToken);

    /// <summary>
    /// Continues a compatible Microsoft checkpoint or starts an incremental import.
    /// </summary>
    public async Task<Guid> ImportMicrosoftAsync(MicrosoftResource resource, string? filter = null, string? select = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting Microsoft import for {Resource}.", resource);
        var runId = await microsoftWorkerFactory().RunAsync(resource, filter, select, cancellationToken);
        logger.LogInformation("Finished Microsoft import for {Resource} run {RunId}.", resource, runId);
        return runId;
    }

    /// <summary>
    /// Starts a full Microsoft import for one resource.
    /// </summary>
    public async Task<Guid> ImportMicrosoftFullAsync(MicrosoftResource resource, string? filter = null, string? select = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting full Microsoft import for {Resource}.", resource);
        var runId = await microsoftWorkerFactory().RunFullAsync(resource, filter, select, cancellationToken);
        logger.LogInformation("Finished full Microsoft import for {Resource} run {RunId}.", resource, runId);
        return runId;
    }

    /// <summary>
    /// Imports one LinkedIn resource incrementally, or fully if no completed run exists.
    /// </summary>
    public async Task<Guid> ImportLinkedInAsync(LinkedInResource resource, string? filter = null, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting LinkedIn import for {Resource}.", resource);
        var runId = await linkedInWorkerFactory().RunAsync(resource, filter, cancellationToken);
        logger.LogInformation("Finished LinkedIn import for {Resource} run {RunId}.", resource, runId);
        return runId;
    }

    /// <summary>
    /// Starts a full LinkedIn import for one resource.
    /// </summary>
    public async Task<Guid> ImportLinkedInFullAsync(LinkedInResource resource, string? filter = null, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting full LinkedIn import for {Resource}.", resource);
        var runId = await linkedInWorkerFactory().RunFullAsync(resource, filter, cancellationToken);
        logger.LogInformation("Finished full LinkedIn import for {Resource} run {RunId}.", resource, runId);
        return runId;
    }
}
