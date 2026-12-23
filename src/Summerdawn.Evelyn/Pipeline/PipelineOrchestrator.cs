using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Coordinates import, conversion, refinement, and cleanup in dependency order.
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
        CleanupMicrosoftContacts = 1 << 14,
        CleanupMicrosoftEmail = 1 << 15,
        CleanupMicrosoftCalendar = 1 << 16,
        CleanupLinkedInConnections = 1 << 17,
        CleanupLinkedInInbox = 1 << 18,
        MaintainRawDatabase = 1 << 19,
        AllMicrosoftImportAndConvert = ImportMicrosoftContacts | ImportMicrosoftEmail | ImportMicrosoftCalendar
            | ConvertMicrosoftContacts | ConvertMicrosoftEmail | ConvertMicrosoftCalendar,
        AllLinkedInImportAndConvert = ImportLinkedInConnections | ImportLinkedInInbox | ConvertLinkedInConnections | ConvertLinkedInInbox,
        AllRefinement = EnrichInteractions | DeduplicateContacts | EnrichContacts | RollupContacts,
        AllMicrosoftCleanup = CleanupMicrosoftContacts | CleanupMicrosoftEmail | CleanupMicrosoftCalendar | MaintainRawDatabase,
        AllLinkedInCleanup = CleanupLinkedInConnections | CleanupLinkedInInbox | MaintainRawDatabase,
        AllCleanup = AllMicrosoftCleanup | AllLinkedInCleanup,
    }

    /// <summary>
    /// Represents standalone command overrides. Combined cycles use incremental imports and normal cleanup across all stored resources.
    /// </summary>
    private readonly record struct StepOptions(bool FullImport = false, bool ForceCleanup = false);

    /// <summary>
    /// Maps atomic operations to service calls in import, conversion, refinement, then cleanup order.
    /// </summary>
    private static readonly SortedDictionary<Steps, Func<IServiceProvider, StepOptions, CancellationToken, Task>> StepActions = new()
    {
        [Steps.ImportMicrosoftContacts] = (provider, options, token) => ImportMicrosoftAsync(provider, MicrosoftResource.Contacts, options.FullImport, token),
        [Steps.ImportMicrosoftEmail] = (provider, options, token) => ImportMicrosoftAsync(provider, MicrosoftResource.Email, options.FullImport, token),
        [Steps.ImportMicrosoftCalendar] = (provider, options, token) => ImportMicrosoftAsync(provider, MicrosoftResource.Calendar, options.FullImport, token),
        [Steps.ImportLinkedInConnections] = (provider, options, token) => ImportLinkedInAsync(provider, LinkedInResource.Connections, options.FullImport, token),
        [Steps.ImportLinkedInInbox] = (provider, options, token) => ImportLinkedInAsync(provider, LinkedInResource.Inbox, options.FullImport, token),
        [Steps.ConvertMicrosoftContacts] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftResource.Contacts, token),
        [Steps.ConvertMicrosoftEmail] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftResource.Email, token),
        [Steps.ConvertMicrosoftCalendar] = (provider, _, token) => ConvertMicrosoftAsync(provider, MicrosoftResource.Calendar, token),
        [Steps.ConvertLinkedInConnections] = (provider, _, token) => ConvertLinkedInAsync(provider, LinkedInResource.Connections, token),
        [Steps.ConvertLinkedInInbox] = (provider, _, token) => ConvertLinkedInAsync(provider, LinkedInResource.Inbox, token),
        [Steps.EnrichInteractions] = (provider, _, token) => RefineAsync(provider, service => service.EnrichInteractionsAsync(token)),
        [Steps.DeduplicateContacts] = (provider, _, token) => RefineAsync(provider, service => service.DeduplicateContactsAsync(token)),
        [Steps.EnrichContacts] = (provider, _, token) => RefineAsync(provider, service => service.EnrichContactsAsync(token)),
        [Steps.RollupContacts] = (provider, _, token) => RefineAsync(provider, service => service.RollupContactsAsync(token)),
        [Steps.CleanupMicrosoftContacts] = (provider, options, token) => CleanupMicrosoftAsync(provider, MicrosoftResource.Contacts, options.ForceCleanup, token),
        [Steps.CleanupMicrosoftEmail] = (provider, options, token) => CleanupMicrosoftAsync(provider, MicrosoftResource.Email, options.ForceCleanup, token),
        [Steps.CleanupMicrosoftCalendar] = (provider, options, token) => CleanupMicrosoftAsync(provider, MicrosoftResource.Calendar, options.ForceCleanup, token),
        [Steps.CleanupLinkedInConnections] = (provider, options, token) => CleanupLinkedInAsync(provider, LinkedInResource.Connections, options.ForceCleanup, token),
        [Steps.CleanupLinkedInInbox] = (provider, options, token) => CleanupLinkedInAsync(provider, LinkedInResource.Inbox, options.ForceCleanup, token),
        [Steps.MaintainRawDatabase] = (provider, _, token) => provider.GetRequiredService<CleanupService>().MaintainDatabaseAsync(token),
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

        return RunStepsAsync(selected, interval, cancellationToken, new StepOptions(FullImport: full));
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

        return RunStepsAsync(selected, interval, cancellationToken, new StepOptions(FullImport: full));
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

        return RunStepsAsync(selected, interval, cancellationToken, new StepOptions(FullImport: full));
    }

    /// <summary>
    /// Runs the ordered refinement steps.
    /// </summary>
    public Task RunRefinementAsync(TimeSpan? interval = null, CancellationToken cancellationToken = default) =>
        RunStepsAsync(Steps.AllRefinement, interval, cancellationToken);

    /// <summary>
    /// Runs cleanup independently of the configured import connectors and resource filters.
    /// </summary>
    /// <param name="connector">Microsoft or LinkedIn, or null for all stored resources.</param>
    /// <param name="interval">The delay between passes, or null for a single pass.</param>
    /// <param name="force">Discards even unconverted and pending payloads. Only allowed for a single pass.</param>
    /// <param name="cancellationToken">Cancels the current pass or the wait between passes.</param>
    public Task RunCleanupAsync(string? connector = null, TimeSpan? interval = null, bool force = false, CancellationToken cancellationToken = default)
    {
        if (force && interval is not null)
        {
            throw new ArgumentException("Forced cleanup cannot be repeated.", nameof(interval));
        }

        var selected = connector switch
        {
            null => Steps.AllCleanup,
            "Microsoft" => Steps.AllMicrosoftCleanup,
            "LinkedIn" => Steps.AllLinkedInCleanup,
            _ => throw new ArgumentException("Connector must be Microsoft or LinkedIn.", nameof(connector)),
        };
        return RunStepsAsync(selected, interval, cancellationToken, new StepOptions(ForceCleanup: force));
    }

    /// <summary>
    /// Runs configured imports and conversions, refinement, and normal cleanup continuously.
    /// </summary>
    public Task RunAsync(TimeSpan interval, CancellationToken cancellationToken = default)
    {
        var selected = GetConfiguredImportSteps();
        return RunStepsAsync(selected | Steps.AllRefinement | Steps.AllCleanup, interval, cancellationToken);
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

    private static Steps GetMicrosoftSteps(MicrosoftResource[]? resources)
    {
        if (resources is null)
        {
            return Steps.AllMicrosoftImportAndConvert;
        }

        var steps = Steps.None;
        foreach (var resource in resources.Distinct())
        {
            steps |= resource switch
            {
                MicrosoftResource.Contacts => Steps.ImportMicrosoftContacts | Steps.ConvertMicrosoftContacts,
                MicrosoftResource.Email => Steps.ImportMicrosoftEmail | Steps.ConvertMicrosoftEmail,
                MicrosoftResource.Calendar => Steps.ImportMicrosoftCalendar | Steps.ConvertMicrosoftCalendar,
                _ => throw new ArgumentOutOfRangeException(nameof(resources), resource, "Unsupported Microsoft import resource."),
            };
        }

        return steps;
    }

    private static Steps GetLinkedInSteps(LinkedInResource[]? resources)
    {
        if (resources is null)
        {
            return Steps.AllLinkedInImportAndConvert;
        }

        var steps = Steps.None;
        foreach (var resource in resources.Distinct())
        {
            steps |= resource switch
            {
                LinkedInResource.Connections => Steps.ImportLinkedInConnections | Steps.ConvertLinkedInConnections,
                LinkedInResource.Inbox => Steps.ImportLinkedInInbox | Steps.ConvertLinkedInInbox,
                _ => throw new ArgumentOutOfRangeException(nameof(resources), resource, "Unsupported LinkedIn import resource."),
            };
        }

        return steps;
    }

    /// <summary>
    /// Runs selected operations in order once, or repeats the cycle when an interval is supplied.
    /// </summary>
    /// <remarks>
    /// Import, conversion and cleanup failures stop the current cycle. In repeating mode, a refinement-step failure is logged and later refinement
    /// steps continue; the next cycle retries the failed step. One-shot calls propagate unexpected failures.
    /// </remarks>
    private async Task RunStepsAsync(Steps selected, TimeSpan? interval, CancellationToken cancellationToken, StepOptions stepOptions = default)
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

                    await RunStepAsync(step, run, stepOptions, interval, cancellationToken);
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
    private async Task RunStepAsync(Steps step, Func<IServiceProvider, StepOptions, CancellationToken, Task> run, StepOptions stepOptions,
        TimeSpan? interval, CancellationToken cancellationToken)
    {
        try
        {
            // A separate scope per step prevents scoped database state leaking across stages or cycles.
            await using var scope = scopeFactory.CreateAsyncScope();
            await run(scope.ServiceProvider, stepOptions, cancellationToken);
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
    private static async Task ImportMicrosoftAsync(IServiceProvider provider, MicrosoftResource resource, bool fullImport,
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
    private static async Task ImportLinkedInAsync(IServiceProvider provider, LinkedInResource resource, bool fullImport,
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
    private static async Task ConvertMicrosoftAsync(IServiceProvider provider, MicrosoftResource resource, CancellationToken cancellationToken) =>
        await provider.GetRequiredService<ConversionService>().ConvertMicrosoftAsync(resource, cancellationToken);

    /// <summary>
    /// Converts one LinkedIn resource after its import phase has completed.
    /// </summary>
    private static async Task ConvertLinkedInAsync(IServiceProvider provider, LinkedInResource resource, CancellationToken cancellationToken) =>
        await provider.GetRequiredService<ConversionService>().ConvertLinkedInAsync(resource, cancellationToken);

    /// <summary>
    /// Cleans one Microsoft resource after refinement.
    /// </summary>
    private static Task CleanupMicrosoftAsync(IServiceProvider provider, MicrosoftResource resource, bool force, CancellationToken cancellationToken) =>
        provider.GetRequiredService<CleanupService>().CleanupMicrosoftAsync(resource, force, cancellationToken);

    /// <summary>
    /// Cleans one LinkedIn resource after refinement.
    /// </summary>
    private static Task CleanupLinkedInAsync(IServiceProvider provider, LinkedInResource resource, bool force, CancellationToken cancellationToken) =>
        provider.GetRequiredService<CleanupService>().CleanupLinkedInAsync(resource, force, cancellationToken);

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
