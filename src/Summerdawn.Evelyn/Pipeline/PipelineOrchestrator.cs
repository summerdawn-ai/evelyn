using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Coordinates configured import, conversion, and refinement operations in dependency order.
/// </summary>
/// <remarks>
/// A nullable interval runs one cycle when absent and repeats complete cycles when supplied.
/// Each operation receives its own scope so scoped database state does not outlive that step.
/// </remarks>
public sealed class PipelineOrchestrator(IServiceScopeFactory scopeFactory, IOptions<PipelineOrchestratorOptions> options,
    ILogger<PipelineOrchestrator> logger)
{
    /// <summary>
    /// Specifies individual pipeline operations and the connector or stage selections that contain them.
    /// </summary>
    [Flags]
    private enum Steps
    {
        None = 0,
        ImportMicrosoftContacts = 1 << 0,
        ImportMicrosoftEmail = 1 << 1,
        ImportMicrosoftCalendar = 1 << 2,
        ImportLinkedInConnections = 1 << 3,
        ImportLinkedInInbox = 1 << 4,
        ConvertMicrosoftContacts = 1 << 5,
        ConvertMicrosoftEmail = 1 << 6,
        ConvertMicrosoftCalendar = 1 << 7,
        ConvertLinkedInConnections = 1 << 8,
        ConvertLinkedInInbox = 1 << 9,
        EnrichInteractions = 1 << 10,
        DeduplicateContacts = 1 << 11,
        EnrichContacts = 1 << 12,
        RollupContacts = 1 << 13,
        AllMicrosoft = ImportMicrosoftContacts | ImportMicrosoftEmail | ImportMicrosoftCalendar
            | ConvertMicrosoftContacts | ConvertMicrosoftEmail | ConvertMicrosoftCalendar,
        AllLinkedIn = ImportLinkedInConnections | ImportLinkedInInbox | ConvertLinkedInConnections | ConvertLinkedInInbox,
        AllRefinement = EnrichInteractions | DeduplicateContacts | EnrichContacts | RollupContacts,
    }

    /// <summary>
    /// Maps atomic operations to service calls in import, conversion, then refinement order.
    /// </summary>
    private static readonly SortedDictionary<Steps, Func<IServiceProvider, CancellationToken, Task>> StepActions = new()
    {
        [Steps.ImportMicrosoftContacts] = (provider, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Contacts, token),
        [Steps.ImportMicrosoftEmail] = (provider, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Email, token),
        [Steps.ImportMicrosoftCalendar] = (provider, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Calendar, token),
        [Steps.ImportLinkedInConnections] = (provider, token) => ImportLinkedInAsync(provider, LinkedInImportResource.Connections, ImportMode.Full, token),
        [Steps.ImportLinkedInInbox] = (provider, token) => ImportLinkedInAsync(provider, LinkedInImportResource.Inbox, ImportMode.Incremental, token),
        [Steps.ConvertMicrosoftContacts] = (provider, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Contacts, token),
        [Steps.ConvertMicrosoftEmail] = (provider, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Email, token),
        [Steps.ConvertMicrosoftCalendar] = (provider, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Calendar, token),
        [Steps.ConvertLinkedInConnections] = (provider, token) => ConvertLinkedInAsync(provider, LinkedInImportResource.Connections, token),
        [Steps.ConvertLinkedInInbox] = (provider, token) => ConvertLinkedInAsync(provider, LinkedInImportResource.Inbox, token),
        [Steps.EnrichInteractions] = (provider, token) => RefineAsync(provider, service => service.EnrichInteractionsAsync(token)),
        [Steps.DeduplicateContacts] = (provider, token) => RefineAsync(provider, service => service.DeduplicateContactsAsync(token)),
        [Steps.EnrichContacts] = (provider, token) => RefineAsync(provider, service => service.EnrichContactsAsync(token)),
        [Steps.RollupContacts] = (provider, token) => RefineAsync(provider, service => service.RollupContactsAsync(token)),
    };

    /// <summary>
    /// Runs imports and conversions for all configured connectors.
    /// </summary>
    public Task RunImportAsync(TimeSpan? interval = null, CancellationToken cancellationToken = default)
    {
        var selected = ConfiguredImportSteps();
        if (selected == Steps.None)
        {
            throw new InvalidOperationException("No Microsoft or LinkedIn connector is configured.");
        }

        return RunStepsAsync(selected, interval, cancellationToken);
    }

    /// <summary>
    /// Runs Microsoft imports and conversions when the connector is configured.
    /// </summary>
    public Task RunMicrosoftImportAsync(TimeSpan? interval = null, CancellationToken cancellationToken = default)
    {
        if (!options.Value.RunMicrosoft)
        {
            throw new InvalidOperationException("The Microsoft connector is not configured.");
        }

        return RunStepsAsync(Steps.AllMicrosoft, interval, cancellationToken);
    }

    /// <summary>
    /// Runs LinkedIn imports and conversions when the connector is configured.
    /// </summary>
    public Task RunLinkedInImportAsync(TimeSpan? interval = null, CancellationToken cancellationToken = default)
    {
        if (!options.Value.RunLinkedIn)
        {
            throw new InvalidOperationException("The LinkedIn connector is not configured.");
        }

        return RunStepsAsync(Steps.AllLinkedIn, interval, cancellationToken);
    }

    /// <summary>
    /// Runs the ordered refinement steps.
    /// </summary>
    public Task RunRefinementAsync(TimeSpan? interval = null, CancellationToken cancellationToken = default) =>
        RunStepsAsync(Steps.AllRefinement, interval, cancellationToken);

    /// <summary>
    /// Runs all configured imports, conversions, and refinement steps continuously.
    /// </summary>
    public Task RunAsync(TimeSpan interval, CancellationToken cancellationToken = default)
    {
        var selected = ConfiguredImportSteps();
        return RunStepsAsync(selected | Steps.AllRefinement, interval, cancellationToken);
    }

    /// <summary>
    /// Selects enabled connectors and reports any that the combined pipeline will skip.
    /// </summary>
    private Steps ConfiguredImportSteps()
    {
        var configured = options.Value;
        if (!configured.RunMicrosoft)
        {
            logger.LogWarning("Skipping {Connector} import and conversion because the connector is not configured.", "Microsoft");
        }

        if (!configured.RunLinkedIn)
        {
            logger.LogWarning("Skipping {Connector} import and conversion because the connector is not configured.", "LinkedIn");
        }

        return (configured.RunMicrosoft ? Steps.AllMicrosoft : Steps.None) | (configured.RunLinkedIn ? Steps.AllLinkedIn : Steps.None);
    }

    /// <summary>
    /// Runs selected operations in order once, or repeats the cycle when an interval is supplied.
    /// </summary>
    /// <remarks>
    /// Import and conversion failures stop the current cycle. In repeating mode, a refinement-step failure is logged and later refinement
    /// steps continue; the next cycle retries the failed step. One-shot calls propagate unexpected failures.
    /// </remarks>
    private async Task RunStepsAsync(Steps selected, TimeSpan? interval, CancellationToken cancellationToken)
    {
        if (interval is { } repeatInterval && repeatInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "The pipeline interval must be greater than zero.");
        }

        do
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Only atomic entries are executable; composite flags select them without changing their sorted dependency order.
                foreach (var (step, run) in StepActions)
                {
                    if ((selected & step) == Steps.None)
                    {
                        continue;
                    }

                    await RunStepAsync(step, run, interval, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (interval is not null)
            {
                logger.LogError(ex, "The pipeline cycle failed and will retry after {Interval}.", interval);
            }

            if (interval is null)
            {
                return;
            }

            await Task.Delay(interval.Value, cancellationToken);
        }
        while (!cancellationToken.IsCancellationRequested);
    }

    /// <summary>
    /// Runs one selected operation with a fresh scope and isolates repeating refinement failures.
    /// </summary>
    private async Task RunStepAsync(Steps step, Func<IServiceProvider, CancellationToken, Task> run, TimeSpan? interval,
        CancellationToken cancellationToken)
    {
        try
        {
            // A separate scope per step prevents scoped database state leaking across stages or cycles.
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (interval is not null && (step & Steps.AllRefinement) != Steps.None)
        {
            // Refinement steps process independent eligible work; a failed step must not starve later steps on every cycle.
            logger.LogError(ex, "The {PipelineStep} refinement step failed; later steps will continue and it will retry after {Interval}.",
                step, interval.Value);
        }
    }

    /// <summary>
    /// Imports one Microsoft resource and verifies that its persisted run completed before conversion can begin.
    /// </summary>
    private static async Task ImportMicrosoftAsync(IServiceProvider provider, MicrosoftImportResource resource, CancellationToken cancellationToken)
    {
        var runId = await provider.GetRequiredService<ImportService>().ImportMicrosoftAsync(
            resource, ImportMode.Incremental, cancellationToken: cancellationToken);
        await EnsureImportCompletedAsync(provider.GetRequiredService<IEvelynRawRepositoryForImport>(), runId, "Microsoft", resource.ToString(), cancellationToken);
    }

    /// <summary>
    /// Imports one LinkedIn resource in its supported mode and verifies its persisted run completed.
    /// </summary>
    private static async Task ImportLinkedInAsync(IServiceProvider provider, LinkedInImportResource resource, ImportMode mode, CancellationToken cancellationToken)
    {
        var runId = await provider.GetRequiredService<ImportService>().ImportLinkedInAsync(resource, mode, cancellationToken: cancellationToken);
        await EnsureImportCompletedAsync(provider.GetRequiredService<IEvelynRawRepositoryForImport>(), runId, "LinkedIn", resource.ToString(), cancellationToken);
    }

    /// <summary>
    /// Runs a refinement pass while leaving per-item failure reporting and retry eligibility to the service.
    /// </summary>
    private static async Task RefineAsync(IServiceProvider provider, Func<RefinementService, Task<RefinementResult>> run)
    {
        // The service logs worker failures and returns their count; these items stay eligible for the next pass.
        // Do not abort later passes when one item fails, or they could be starved on every repeated cycle.
        await run(provider.GetRequiredService<RefinementService>());
    }

    /// <summary>
    /// Converts one Microsoft resource after its import phase has completed.
    /// </summary>
    private static async Task ConvertMicrosoftAsync(IServiceProvider provider, MicrosoftImportResource resource, CancellationToken cancellationToken) =>
        await provider.GetRequiredService<ConversionService>().ConvertMicrosoftAsync(resource, cancellationToken);

    /// <summary>
    /// Converts one LinkedIn resource after its import phase has completed.
    /// </summary>
    private static async Task ConvertLinkedInAsync(IServiceProvider provider, LinkedInImportResource resource, CancellationToken cancellationToken) =>
        await provider.GetRequiredService<ConversionService>().ConvertLinkedInAsync(resource, cancellationToken);

    /// <summary>
    /// Rejects an import run that did not reach the completed state.
    /// </summary>
    private static async Task EnsureImportCompletedAsync(IEvelynRawRepositoryForImport repository, Guid runId, string source, string resource,
        CancellationToken cancellationToken)
    {
        var run = await repository.LoadRunAsync(runId, cancellationToken)
            ?? throw new InvalidOperationException($"{source} {resource} import run {runId} was not persisted.");
        if (run.State != ImportRunState.Completed.ToString())
        {
            string error = run.LastErrorResponseJson ?? "No error details were recorded.";
            throw new InvalidOperationException($"{source} {resource} import run {runId} ended in state '{run.State}'. Error: {error}");
        }
    }
}
