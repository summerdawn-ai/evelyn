using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Pipeline;


/// <summary>
/// Dispatches direct provider imports that stream connector pages into the raw database.
/// </summary>
public sealed class ImportService(Func<MicrosoftImportWorker> microsoftWorkerFactory, Func<LinkedInImportWorker> linkedInWorkerFactory,
    ILogger<ImportService> logger)
{
    /// <summary>
    /// Runs one direct Microsoft import.
    /// </summary>
    /// <param name="resource">The Microsoft resource to import.</param>
    /// <param name="mode">The direct import mode.</param>
    /// <param name="resumeRunId">The optional run identifier for resume mode.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="filter">The optional OData filter for full imports.</param>
    /// <param name="select">The optional select clause for full imports.</param>
    /// <param name="startDateTimeUtc">The optional calendar range start for full imports.</param>
    /// <param name="endDateTimeUtc">The optional calendar range end for full imports.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> ImportMicrosoftAsync(MicrosoftImportResource resource, ImportMode mode = ImportMode.Full, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null,
        string? filter = null, string? select = null, DateTime? startDateTimeUtc = null, DateTime? endDateTimeUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting direct Microsoft {Mode} import for {Resource}.", mode, resource);

        var runId = await microsoftWorkerFactory().RunAsync(resource, mode, resumeRunId, fromTimestampUtc, filter, select, startDateTimeUtc, endDateTimeUtc,
            cancellationToken);
        logger.LogInformation("Finished direct Microsoft {Mode} import for {Resource} run {RunId}.", mode, resource, runId);
        return runId;
    }

    /// <summary>
    /// Runs one direct LinkedIn import.
    /// </summary>
    /// <param name="resource">The LinkedIn resource to import.</param>
    /// <param name="mode">The direct import mode.</param>
    /// <param name="resumeRunId">The optional run identifier for resume mode.</param>
    /// <param name="fromTimestampUtc">The optional incremental baseline timestamp.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The persisted run identifier.</returns>
    public async Task<Guid> ImportLinkedInAsync(LinkedInImportResource resource, ImportMode mode = ImportMode.Full, Guid? resumeRunId = null, DateTime? fromTimestampUtc = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting direct LinkedIn {Mode} import for {Resource}.", mode, resource);

        var runId = await linkedInWorkerFactory().RunAsync(resource, mode, resumeRunId, fromTimestampUtc, cancellationToken);
        logger.LogInformation("Finished direct LinkedIn {Mode} import for {Resource} run {RunId}.", mode, resource, runId);
        return runId;
    }
}
