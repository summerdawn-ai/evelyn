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
    private static readonly SortedDictionary<Steps, Func<IServiceProvider, bool, CancellationToken, Task>> StepActions = new()
    {
        [Steps.ImportMicrosoftContacts] = (provider, fullImport, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Contacts, fullImport, token),
        [Steps.ImportMicrosoftEmail] = (provider, fullImport, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Email, fullImport, token),
        [Steps.ImportMicrosoftCalendar] = (provider, fullImport, token) => ImportMicrosoftAsync(provider, MicrosoftImportResource.Calendar, fullImport, token),
        [Steps.ImportLinkedInConnections] = (provider, fullImport, token) => ImportLinkedInAsync(provider, LinkedInImportResource.Connections, fullImport, token),
        [Steps.ImportLinkedInInbox] = (provider, fullImport, token) => ImportLinkedInAsync(provider, LinkedInImportResource.Inbox, fullImport, token),
        [Steps.ConvertMicrosoftContacts] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Contacts, token),
        [Steps.ConvertMicrosoftEmail] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Email, token),
        [Steps.ConvertMicrosoftCalendar] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftImportResource.Calendar, token),
        [Steps.ConvertLinkedInConnections] = (provider, _, token) => ConvertLinkedInAsync(provider, LinkedInImportResource.Connections, token),
        [Steps.ConvertLinkedInInbox] = (provider, _, token) => ConvertLinkedInAsync(provider, LinkedInImportResource.Inbox, token),
        [Steps.EnrichInteractions] = (provider, _, token) => RefineAsync(provider, service => service.EnrichInteractionsAsync(token)),
        [Steps.DeduplicateContacts] = (provider, _, token) => RefineAsync(provider, service => service.DeduplicateContactsAsync(token)),
        [Steps.EnrichContacts] = (provider, _, token) => RefineAsync(provider, service => service.EnrichContactsAsync(token)),
        [Steps.RollupContacts] = (provider, _, token) => RefineAsync(provider, service => service.RollupContactsAsync(token)),
    };

    /// <summary>
    /// Runs imports and conversions for all configured connectors, optionally without incremental baselines.
    /// </summary>
    public Task RunImportAsync(TimeSpan? interval = null, bool full = false, CancellationToken cancellationToken = default)
    {
        var selected = GetConfiguredImportSteps();
        if (!options.Value.RunMicrosoft && !options.Value.RunLinkedIn)
        {
            throw new InvalidOperationException("No Microsoft or LinkedIn connector is configured.");
        }

        return RunStepsAsync(selected, interval, cancellationToken, full);
    }

    /// <summary>
    /// Runs Microsoft imports and conversions when the connector is configured, optionally without incremental baselines.
    /// </summary>
    public Task RunMicrosoftImportAsync(TimeSpan? interval = null, bool full = false, CancellationToken cancellationToken = default)
    {
        if (!options.Value.RunMicrosoft)
        {
            throw new InvalidOperationException("The Microsoft connector is not configured.");
        }

        ImportFilterHelper.ValidateInteractionMaxAge(options.Value.MicrosoftFilter.InteractionMaxAge);
        var selected = GetMicrosoftSteps(options.Value.MicrosoftFilter.Resources);
        if (selected == Steps.None)
        {
            logger.LogInformation("Skipping {Connector} import and conversion because no resources are selected.", "Microsoft");
        }

        return RunStepsAsync(selected, interval, cancellationToken, full);
    }

    /// <summary>
    /// Runs LinkedIn imports and conversions when the connector is configured, optionally without incremental baselines.
    /// </summary>
    public Task RunLinkedInImportAsync(TimeSpan? interval = null, bool full = false, CancellationToken cancellationToken = default)
    {
        if (!options.Value.RunLinkedIn)
        {
            throw new InvalidOperationException("The LinkedIn connector is not configured.");
        }

        ImportFilterHelper.ValidateInteractionMaxAge(options.Value.LinkedInFilter.InteractionMaxAge);
        var selected = GetLinkedInSteps(options.Value.LinkedInFilter.Resources);
        if (selected == Steps.None)
        {
            logger.LogInformation("Skipping {Connector} import and conversion because no resources are selected.", "LinkedIn");
        }

        return RunStepsAsync(selected, interval, cancellationToken, full);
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
        var selected = GetConfiguredImportSteps();
        return RunStepsAsync(selected | Steps.AllRefinement, interval, cancellationToken);
    }

    /// <summary>
    /// Selects enabled connectors and reports any that the combined pipeline will skip.
    /// </summary>
    private Steps GetConfiguredImportSteps()
    {
        var configured = options.Value;
        if (!configured.RunMicrosoft)
        {
            logger.LogWarning("Skipping {Connector} import and conversion because the connector is not configured.", "Microsoft");
        }
        else
        {
            ImportFilterHelper.ValidateInteractionMaxAge(configured.MicrosoftFilter.InteractionMaxAge);
        }

        if (!configured.RunLinkedIn)
        {
            logger.LogWarning("Skipping {Connector} import and conversion because the connector is not configured.", "LinkedIn");
        }
        else
        {
            ImportFilterHelper.ValidateInteractionMaxAge(configured.LinkedInFilter.InteractionMaxAge);
        }

        var microsoftSteps = configured.RunMicrosoft
            ? GetMicrosoftSteps(configured.MicrosoftFilter.Resources)
            : Steps.None;
        var linkedInSteps = configured.RunLinkedIn
            ? GetLinkedInSteps(configured.LinkedInFilter.Resources)
            : Steps.None;
        if (configured.RunMicrosoft && microsoftSteps == Steps.None)
        {
            logger.LogInformation("Skipping {Connector} import and conversion because no resources are selected.", "Microsoft");
        }

        if (configured.RunLinkedIn && linkedInSteps == Steps.None)
        {
            logger.LogInformation("Skipping {Connector} import and conversion because no resources are selected.", "LinkedIn");
        }

        return microsoftSteps | linkedInSteps;
    }

    private static Steps GetMicrosoftSteps(MicrosoftImportResource[]? resources)
    {
        if (resources is null)
        {
            return Steps.AllMicrosoft;
        }

        var steps = Steps.None;
        foreach (var resource in resources.Distinct())
        {
            steps |= resource switch
            {
                MicrosoftImportResource.Contacts => Steps.ImportMicrosoftContacts | Steps.ConvertMicrosoftContacts,
                MicrosoftImportResource.Email => Steps.ImportMicrosoftEmail | Steps.ConvertMicrosoftEmail,
                MicrosoftImportResource.Calendar => Steps.ImportMicrosoftCalendar | Steps.ConvertMicrosoftCalendar,
                _ => throw new ArgumentOutOfRangeException(nameof(resources), resource, "Unsupported Microsoft import resource."),
            };
        }

        return steps;
    }

    private static Steps GetLinkedInSteps(LinkedInImportResource[]? resources)
    {
        if (resources is null)
        {
            return Steps.AllLinkedIn;
        }

        var steps = Steps.None;
        foreach (var resource in resources.Distinct())
        {
            steps |= resource switch
            {
                LinkedInImportResource.Connections => Steps.ImportLinkedInConnections | Steps.ConvertLinkedInConnections,
                LinkedInImportResource.Inbox => Steps.ImportLinkedInInbox | Steps.ConvertLinkedInInbox,
                _ => throw new ArgumentOutOfRangeException(nameof(resources), resource, "Unsupported LinkedIn import resource."),
            };
        }

        return steps;
    }

    /// <summary>
    /// Runs selected operations in order once, or repeats the cycle when an interval is supplied.
    /// </summary>
    /// <remarks>
    /// Import and conversion failures stop the current cycle. In repeating mode, a refinement-step failure is logged and later refinement
    /// steps continue; the next cycle retries the failed step. One-shot calls propagate unexpected failures.
    /// </remarks>
    private async Task RunStepsAsync(Steps selected, TimeSpan? interval, CancellationToken cancellationToken, bool fullImport = false)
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

                    await RunStepAsync(step, run, fullImport, interval, cancellationToken);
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
    private async Task RunStepAsync(Steps step, Func<IServiceProvider, bool, CancellationToken, Task> run, bool fullImport,
        TimeSpan? interval, CancellationToken cancellationToken)
    {
        try
        {
            // A separate scope per step prevents scoped database state leaking across stages or cycles.
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider, fullImport, cancellationToken);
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
    /// Imports one Microsoft resource in incremental or full mode and verifies that its persisted run completed before conversion can begin.
    /// </summary>
    private static async Task ImportMicrosoftAsync(IServiceProvider provider, MicrosoftImportResource resource, bool fullImport,
        CancellationToken cancellationToken)
    {
        string? filter = ImportFilterHelper.GetMicrosoftFilter(resource,
            provider.GetRequiredService<IOptions<PipelineOrchestratorOptions>>().Value.MicrosoftFilter.InteractionMaxAge);
        var importService = provider.GetRequiredService<ImportService>();
        var runId = fullImport
            ? await importService.ImportMicrosoftFullAsync(resource, filter, cancellationToken: cancellationToken)
            : await importService.ImportMicrosoftAsync(resource, filter, cancellationToken: cancellationToken);
        await EnsureImportCompletedAsync(provider.GetRequiredService<IEvelynRawRepositoryForImport>(), runId, "Microsoft", resource.ToString(), cancellationToken);
    }

    /// <summary>
    /// Imports one LinkedIn resource in incremental or full mode and verifies its persisted run completed.
    /// </summary>
    private static async Task ImportLinkedInAsync(IServiceProvider provider, LinkedInImportResource resource, bool fullImport,
        CancellationToken cancellationToken)
    {
        string? filter = ImportFilterHelper.GetLinkedInFilter(resource,
            provider.GetRequiredService<IOptions<PipelineOrchestratorOptions>>().Value.LinkedInFilter.InteractionMaxAge);
        var importService = provider.GetRequiredService<ImportService>();
        var runId = fullImport
            ? await importService.ImportLinkedInFullAsync(resource, filter, cancellationToken)
            : await importService.ImportLinkedInAsync(resource, filter, cancellationToken);
        await EnsureImportCompletedAsync(provider.GetRequiredService<IEvelynRawRepositoryForImport>(), runId, "LinkedIn", resource.ToString(), cancellationToken);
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

    /// <summary>
    /// Runs a refinement pass while leaving per-item failure reporting and retry eligibility to the service.
    /// </summary>
    private static async Task RefineAsync(IServiceProvider provider, Func<RefinementService, Task<RefinementResult>> run)
    {
        // The service logs worker failures and returns their count; these items stay eligible for the next pass.
        // Do not abort later passes when one item fails, or they could be starved on every repeated cycle.
        await run(provider.GetRequiredService<RefinementService>());
    }
}
