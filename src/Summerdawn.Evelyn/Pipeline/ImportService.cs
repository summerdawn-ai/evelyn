using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Dispatches provider imports that stream connector pages into the raw database.
/// </summary>
public sealed class ImportService(Func<MicrosoftImportWorker> microsoftWorkerFactory, Func<LinkedInImportWorker> linkedInWorkerFactory, ILogger<ImportService> logger)
{
    /// <summary>
    /// Imports one Microsoft resource incrementally, or fully if no completed run exists.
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
    /// Resumes a Microsoft import with its original request details.
    /// </summary>
    public async Task<Guid> ResumeMicrosoftAsync(MicrosoftResource resource, Guid? resumeRunId = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Resuming Microsoft import for {Resource}.", resource);
        var runId = await microsoftWorkerFactory().ResumeAsync(resource, resumeRunId, cancellationToken);
        logger.LogInformation("Finished resumed Microsoft import for {Resource} run {RunId}.", resource, runId);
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

    /// <summary>
    /// Resumes a LinkedIn import with its original request details.
    /// </summary>
    public async Task<Guid> ResumeLinkedInAsync(LinkedInResource resource, Guid? resumeRunId = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Resuming LinkedIn import for {Resource}.", resource);
        var runId = await linkedInWorkerFactory().ResumeAsync(resource, resumeRunId, cancellationToken);
        logger.LogInformation("Finished resumed LinkedIn import for {Resource} run {RunId}.", resource, runId);
        return runId;
    }
}
