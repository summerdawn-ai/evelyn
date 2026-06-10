using System.Globalization;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Coordinates stage-three enrichment for derived interactions and contacts.
/// </summary>
public sealed class EnrichService(
    EvelynDerivedDbContext dbContext, IEvelynRawRepository rawRepository,
    Func<string?, IEvelynRawRepository> rawRepositoryFactory, InteractionFilter filter,
    InteractionPromptBuilder interactionPromptBuilder, InteractionEnricher interactionEnricher,
    IContactManager contactManager, ILinkedInProfileClient linkedInProfileClient, ContactEnricher contactEnricher,
    IOptions<EnrichServiceOptions> options, ILogger<EnrichService> logger) : IDisposable
{
    private readonly SemaphoreSlim commitGate = new(1, 1);

    #region Public

    /// <summary>
    /// Runs the stage-three enrichment pipeline over derived interactions first and contacts afterwards.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="cancellationToken">Cancels the enrichment run.</param>
    /// <returns>A summary of the enrichment run.</returns>
    public async Task<EnrichRunResult> RunAsync(string? rawDatabasePath = null, CancellationToken cancellationToken = default)
    {
        var snapshot = rawDatabasePath is null
            ? await rawRepository.LoadRawEnrichmentSnapshotAsync(cancellationToken)
            : await rawRepositoryFactory(rawDatabasePath).LoadRawEnrichmentSnapshotAsync(cancellationToken);

        await contactManager.InitializeAsync(cancellationToken);

        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var interactionStats = await EnrichInteractionsAsync(snapshot, stats, cancellationToken);
        var contactStats = await EnrichContactsAsync(snapshot, stats, cancellationToken);

        return new EnrichRunResult(
            interactionStats.Processed, interactionStats.FilteredPrivate, interactionStats.FilteredIrrelevant,
            contactStats.Processed, contactStats.Skipped, interactionStats.Errors + contactStats.Errors, stats);
    }

    /// <summary>
    /// Disposes the owned agent wrapper components.
    /// </summary>
    public void Dispose()
    {
        commitGate.Dispose();
        filter.Dispose();
        interactionEnricher.Dispose();
        contactEnricher.Dispose();
    }

    #endregion

    #region Interactions

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all collated interactions.
    /// </summary>
    private async Task<InteractionStageStats> EnrichInteractionsAsync(RawEnrichmentSnapshot snapshot, IDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // --- Load the current interaction queue in a stable processing order.
        var interactions = await dbContext.Interactions
            .AsNoTracking()
            .Include(interaction => interaction.Participations)
            .ThenInclude(participation => participation.Contact)
            .Where(interaction => interaction.ProcessingState == DerivedProcessingStates.Collated)
            .OrderBy(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc ?? interaction.CreatedUtc)
            .ThenBy(interaction => interaction.Id)
            .ToListAsync(cancellationToken);

        logger.LogInformation("Starting interaction enrichment for {InteractionCount} unenriched interactions.", interactions.Count);

        var progress = new InteractionProgress();

        // --- Let workers overlap the slow agent calls, but serialize the derived-db mutations.
        await Parallel.ForEachAsync(
            interactions,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrentWorkers,
                CancellationToken = cancellationToken,
            },
            async (interaction, workerCancellationToken) =>
            {
                try
                {
                    var pending = await RunInteractionAgentPhaseAsync(interaction, snapshot, workerCancellationToken);
                    if (pending is null)
                    {
                        return;
                    }

                    await CommitInteractionResultAsync(pending, progress, stats, interactions.Count, workerCancellationToken);
                }
                catch (OperationCanceledException) when (workerCancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    await RecordInteractionFailureAsync(interaction, ex, progress, workerCancellationToken);
                }
            });

        logger.LogInformation("Finished interaction enrichment with {Processed} processed interactions, {FilteredPrivate} private filters, "
            + "{FilteredIrrelevant} irrelevant filters, {Errors} errors, and {Remaining} interactions remaining.",
            progress.Processed,
            progress.FilteredPrivate,
            progress.FilteredIrrelevant,
            progress.Errors,
            interactions.Count - progress.Processed);

        return new InteractionStageStats(progress.Processed, progress.FilteredPrivate, progress.FilteredIrrelevant, progress.Errors);
    }

    /// <summary>
    /// Runs the interaction agent work and returns the pending commit payload for one interaction.
    /// </summary>
    private async Task<PendingInteractionResult?> RunInteractionAgentPhaseAsync(
        InteractionEntity interaction, RawEnrichmentSnapshot snapshot, CancellationToken cancellationToken)
    {
        var context = BuildInteractionContext(interaction);
        var sourceRef = SourceReferenceParser.TryParse(context.Interaction.SourceReference);
        if (sourceRef is null)
        {
            // Unparseable source references cannot be enriched safely, so leave them untouched.
            logger.LogDebug("Skipping interaction {InteractionId} because its source reference could not be parsed.", interaction.Id);
            return null;
        }

        // --- Run the fast privacy and relevance gate before doing any enrichment work.
        string filterPrompt = interactionPromptBuilder.BuildFilterPrompt(context, sourceRef, snapshot);
        var filterResult = await filter.FilterAsync(filterPrompt, sourceRef.InteractionType, cancellationToken);
        if (filterResult.IsPrivate || filterResult.IsIrrelevant)
        {
            return new PendingInteractionResult(
                context,
                sourceRef,
                filterResult,
                [],
                null,
                DateTimeOffset.UtcNow);
        }

        var rawParticipants = interactionPromptBuilder.ExtractRawParticipants(sourceRef, snapshot);
        var enrichment = await interactionEnricher.EnrichAsync(context, sourceRef, snapshot, cancellationToken);
        return new PendingInteractionResult(
            context,
            sourceRef,
            filterResult,
            rawParticipants,
            enrichment,
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Serializes the interaction commit so EF Core and contact-resolution state stay single-writer.
    /// </summary>
    private async Task CommitInteractionResultAsync(
        PendingInteractionResult pending, InteractionProgress progress, IDictionary<string, int> stats, int totalCount,
        CancellationToken cancellationToken)
    {
        await commitGate.WaitAsync(cancellationToken);

        try
        {
            InteractionEnrichmentOutcome outcome;
            if (pending.FilterResult.IsPrivate || pending.FilterResult.IsIrrelevant)
            {
                await MarkInteractionFilteredAsync(
                    pending.Context.Interaction.Id,
                    pending.FilterResult,
                    pending.TimestampUtc,
                    cancellationToken);
                outcome = GetFilteredOutcome(pending.FilterResult);
            }
            else
            {
                var linkedContactIds = new HashSet<string>(pending.Context.LinkedContactIds, StringComparer.Ordinal);
                string[] knownNames =
                [
                    .. pending.Context.LinkedContactNames,
                    .. pending.RawParticipants
                        .Select(participant => participant.Name)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Select(name => name!),
                ];

                var deterministicParticipations = await BuildDeterministicParticipationsAsync(
                    pending.Context.Interaction.Id,
                    pending.RawParticipants,
                    linkedContactIds,
                    cancellationToken);
                if (deterministicParticipations.Count > 0)
                {
                    await AddParticipationsAsync(deterministicParticipations, cancellationToken);
                }

                var suggestedParticipations = await BuildSuggestedParticipationsAsync(
                    pending.Context.Interaction.Id,
                    pending.Enrichment?.SuggestedContacts ?? [],
                    knownNames,
                    linkedContactIds,
                    cancellationToken);
                if (suggestedParticipations.Count > 0)
                {
                    await AddParticipationsAsync(suggestedParticipations, cancellationToken);
                }

                await SaveInteractionEnrichmentAsync(
                    pending.Context.Interaction.Id,
                    pending.Enrichment?.Summary,
                    pending.Enrichment?.Topics ?? [],
                    DerivedProcessingStates.Enriched,
                    pending.TimestampUtc,
                    cancellationToken);
                outcome = InteractionEnrichmentOutcome.Enriched;
            }

            progress.Processed++;
            switch (outcome)
            {
                case InteractionEnrichmentOutcome.FilteredPrivate:
                    progress.FilteredPrivate++;
                    IncrementStat(stats, $"Filtered:{pending.SourceRef.InteractionType}");
                    break;
                case InteractionEnrichmentOutcome.FilteredIrrelevant:
                    progress.FilteredIrrelevant++;
                    IncrementStat(stats, $"Filtered:{pending.SourceRef.InteractionType}");
                    break;
                case InteractionEnrichmentOutcome.FilteredPrivateAndIrrelevant:
                    progress.FilteredPrivate++;
                    progress.FilteredIrrelevant++;
                    IncrementStat(stats, $"Filtered:{pending.SourceRef.InteractionType}");
                    break;
                case InteractionEnrichmentOutcome.Enriched:
                    IncrementStat(stats, pending.SourceRef.InteractionType);
                    break;
            }

            logger.LogInformation(
                "Processed interaction {Interaction} ({Processed}/{Total}) as {Outcome}.",
                pending.Context.Interaction.ToDisplayString(),
                progress.Processed,
                totalCount,
                outcome);
        }
        finally
        {
            commitGate.Release();
        }
    }

    /// <summary>
    /// Resolves directly observable raw participants into deterministic participation rows.
    /// </summary>
    private async Task<List<ParticipationEntity>> BuildDeterministicParticipationsAsync(
        string interactionId,
        IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> rawParticipants,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationEntity>();
        string persistedUtc = FormatUtc(DateTimeOffset.UtcNow);

        foreach (var rawParticipant in rawParticipants)
        {
            var resolution = await contactManager.ResolveOrCreateAsync(
                rawParticipant.Address,
                rawParticipant.Name,
                rawParticipant.LinkedInProfileUrl,
                allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            string evidence = BuildDeterministicEvidence(rawParticipant, resolution.Evidence);
            participations.Add(
                new ParticipationEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    InteractionId = interactionId,
                    ContactId = resolution.Contact.Id,
                    LinkKind = "Participant",
                    SourceMethod = "Deterministic",
                    Confidence = resolution.Confidence,
                    Evidence = evidence,
                    CreatedUtc = persistedUtc,
                    LastUpdatedUtc = persistedUtc,
                });
        }

        return participations;
    }

    /// <summary>
    /// Turns agent-suggested contacts into participation rows after duplicate suppression.
    /// </summary>
    private async Task<List<ParticipationEntity>> BuildSuggestedParticipationsAsync(
        string interactionId,
        IReadOnlyList<SuggestedContact> suggestedContacts,
        IReadOnlyList<string> knownNames,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationEntity>();
        string persistedUtc = FormatUtc(DateTimeOffset.UtcNow);

        foreach (var suggestedContact in suggestedContacts)
        {
            if (NameOverlaps(suggestedContact.Name, knownNames))
            {
                continue;
            }

            var resolution = await contactManager.ResolveOrCreateAsync(null, suggestedContact.Name, null, allowCreate: true, cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            participations.Add(
                new ParticipationEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    InteractionId = interactionId,
                    ContactId = resolution.Contact.Id,
                    LinkKind = "Participant",
                    SourceMethod = "Llm",
                    Confidence = resolution.Confidence,
                    Evidence = ConvertHeuristics.BestNonEmpty(
                        suggestedContact.Evidence,
                        $"Suggested by interaction enrichment for '{suggestedContact.Name}'."),
                    CreatedUtc = persistedUtc,
                    LastUpdatedUtc = persistedUtc,
                });
        }

        return participations;
    }

    /// <summary>
    /// Adds new participations while preserving the repository's duplicate-ignore behavior.
    /// </summary>
    private async Task AddParticipationsAsync(IReadOnlyCollection<ParticipationEntity> participations, CancellationToken cancellationToken)
    {
        if (participations.Count == 0)
        {
            return;
        }

        string[] interactionIds = participations.Select(participation => participation.InteractionId).Distinct(StringComparer.Ordinal).ToArray();
        string[] contactIds = participations.Select(participation => participation.ContactId).Distinct(StringComparer.Ordinal).ToArray();

        // Match the repository's duplicate rules before inserting so reruns stay idempotent.
        var existingKeys = (await dbContext.Participations
                .AsNoTracking()
                .Where(participation => interactionIds.Contains(participation.InteractionId) && contactIds.Contains(participation.ContactId))
                .Select(participation => new
                {
                    participation.InteractionId,
                    participation.ContactId,
                    participation.LinkKind,
                    participation.SourceMethod,
                })
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var pendingEntities = participations
            .Where(participation => !existingKeys.Contains(new
            {
                participation.InteractionId,
                participation.ContactId,
                participation.LinkKind,
                participation.SourceMethod,
            }))
            .Select(participation => new ParticipationEntity
            {
                Id = participation.Id,
                InteractionId = participation.InteractionId,
                ContactId = participation.ContactId,
                LinkKind = participation.LinkKind,
                SourceMethod = participation.SourceMethod,
                Confidence = participation.Confidence,
                Evidence = participation.Evidence,
                CreatedUtc = participation.CreatedUtc,
                LastUpdatedUtc = participation.LastUpdatedUtc,
            })
            .ToArray();

        if (pendingEntities.Length == 0)
        {
            return;
        }

        await dbContext.Participations.AddRangeAsync(pendingEntities, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Saves one interaction's enrichment output and replaces the topic/progress attributes as a unit.
    /// </summary>
    private async Task SaveInteractionEnrichmentAsync(
        string interactionId, string? summary, IReadOnlyList<string> topics, string processingState,
        DateTimeOffset timestampUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var interaction = await dbContext.Interactions.SingleOrDefaultAsync(candidate => candidate.Id == interactionId, cancellationToken)
            ?? throw new InvalidOperationException($"Interaction '{interactionId}' was not found.");

        interaction.Summary = summary;
        interaction.IsConfidential = false;
        interaction.IsIrrelevant = false;
        interaction.ProcessingState = processingState;
        interaction.LastUpdatedUtc = FormatUtc(timestampUtc);

        // Replace generated attributes in one transaction so retries never accumulate stale topics.
        await dbContext.InteractionAttributes
            .Where(attribute => attribute.InteractionId == interactionId && (attribute.Type == "Topic" || attribute.Type == "LlmEnriched"))
            .ExecuteDeleteAsync(cancellationToken);

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await dbContext.InteractionAttributes.AddAsync(
                new InteractionAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    InteractionId = interactionId,
                    Type = "Topic",
                    Value = topic,
                    SourceMethod = "Llm",
                    Confidence = 0.9,
                    Evidence = null,
                    CreatedUtc = FormatUtc(timestampUtc),
                },
                cancellationToken);
        }

        await dbContext.InteractionAttributes.AddAsync(
            new InteractionAttributeEntity
            {
                Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                InteractionId = interactionId,
                Type = "LlmEnriched",
                Value = FormatUtc(timestampUtc),
                SourceMethod = "Llm",
                Confidence = 1.0,
                Evidence = null,
                CreatedUtc = FormatUtc(timestampUtc),
            },
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Commits one filtered interaction outcome without running the full enrichment write path.
    /// </summary>
    private async Task MarkInteractionFilteredAsync(
        string interactionId, InteractionFilterResult filterResult, DateTimeOffset timestampUtc,
        CancellationToken cancellationToken)
    {
        var interaction = await dbContext.Interactions.SingleOrDefaultAsync(candidate => candidate.Id == interactionId, cancellationToken)
            ?? throw new InvalidOperationException($"Interaction '{interactionId}' was not found.");
        interaction.IsConfidential = filterResult.IsPrivate;
        interaction.IsIrrelevant = filterResult.IsIrrelevant;
        interaction.ProcessingState = DerivedProcessingStates.Filtered;
        interaction.LastUpdatedUtc = FormatUtc(timestampUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Records one interaction failure under the same serialization gate used for successful writes.
    /// </summary>
    private async Task RecordInteractionFailureAsync(
        InteractionEntity interaction, Exception exception, InteractionProgress progress, CancellationToken cancellationToken)
    {
        await commitGate.WaitAsync(cancellationToken);
        try
        {
            progress.Errors++;
            logger.LogError(exception, "Failed to enrich interaction {Interaction}", interaction.ToDisplayString());
        }
        finally
        {
            commitGate.Release();
        }
    }

    /// <summary>
    /// Builds the agent-only interaction result that a worker later commits under the write gate.
    /// </summary>
    private static EnrichInteractionContext BuildInteractionContext(InteractionEntity interaction) =>
        new(
            interaction,
            interaction.Participations.Select(participation => participation.Contact.DisplayName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            interaction.Participations
                .Select(participation => participation.ContactId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToArray());

    /// <summary>
    /// Computes the filtered interaction outcome enum from the filter result flags.
    /// </summary>
    private static InteractionEnrichmentOutcome GetFilteredOutcome(InteractionFilterResult filterResult) =>
        filterResult switch
        {
            { IsPrivate: true, IsIrrelevant: true } => InteractionEnrichmentOutcome.FilteredPrivateAndIrrelevant,
            { IsPrivate: true } => InteractionEnrichmentOutcome.FilteredPrivate,
            _ => InteractionEnrichmentOutcome.FilteredIrrelevant,
        };

    /// <summary>
    /// Appends the raw participant hint to the contact-resolution evidence when one is available.
    /// </summary>
    private static string BuildDeterministicEvidence((string? Address, string? Name, string? LinkedInProfileUrl) participant, string resolutionEvidence)
    {
        string? participantHint = ConvertHeuristics.BestNonEmpty(participant.Name, participant.Address, participant.LinkedInProfileUrl);
        return participantHint is null
            ? resolutionEvidence
            : $"{resolutionEvidence} Source participant: {participantHint}.";
    }

    /// <summary>
    /// Checks whether a suggested name overlaps an already known participant by normalized full, first, or last name.
    /// </summary>
    private static bool NameOverlaps(string? suggestedName, IReadOnlyList<string> knownNames)
    {
        if (string.IsNullOrWhiteSpace(suggestedName))
        {
            return false;
        }

        var suggestedKeys = ConvertHeuristics.NameKeys(suggestedName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string knownName in knownNames)
        {
            foreach (string key in ConvertHeuristics.NameKeys(knownName))
            {
                if (suggestedKeys.Contains(key))
                {
                    return true;
                }
            }
        }

        return false;
    }

    #endregion

    #region Contacts

    /// <summary>
    /// Runs the contact-enrichment pass after interaction enrichment has finished creating candidate contacts.
    /// </summary>
    private async Task<ContactStageStats> EnrichContactsAsync(RawEnrichmentSnapshot snapshot, IDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // --- Load only the remaining contact queue because interaction enrichment may have created new provisional rows.
        var contacts = await dbContext.Contacts
            .AsNoTracking()
            .Include(contact => contact.Identities)
            .Where(contact => contact.ProcessingState == DerivedProcessingStates.Provisional)
            .OrderBy(contact => contact.Id)
            .ToListAsync(cancellationToken);

        logger.LogInformation("Starting contact enrichment for {ContactCount} unenriched contacts.", contacts.Count);

        var progress = new ContactProgress();

        // --- Let workers overlap the LLM calls, but serialize writes back into the derived graph.
        await Parallel.ForEachAsync(
            contacts,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrentWorkers,
                CancellationToken = cancellationToken,
            },
            async (contact, workerCancellationToken) =>
            {
                try
                {
                    var pending = await RunContactAgentPhaseAsync(contact, snapshot, workerCancellationToken);
                    await CommitContactResultAsync(pending, progress, stats, contacts.Count, workerCancellationToken);
                }
                catch (OperationCanceledException) when (workerCancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    await RecordContactFailureAsync(contact, ex, progress, workerCancellationToken);
                }
            });

        logger.LogInformation("Finished contact enrichment with {Processed} processed contacts, {Skipped} skipped contacts, "
            + "{Errors} errors, and {Remaining} contacts remaining.",
            progress.Processed,
            progress.Skipped,
            progress.Errors,
            contacts.Count - progress.Processed - progress.Skipped);

        return new ContactStageStats(progress.Processed, progress.Skipped, progress.Errors);
    }

    /// <summary>
    /// Runs the contact agent phase and returns the pending commit payload for one contact.
    /// </summary>
    private async Task<PendingContactResult> RunContactAgentPhaseAsync(
        ContactEntity contact, RawEnrichmentSnapshot snapshot, CancellationToken cancellationToken)
    {
        var context = await BuildContactContextAsync(contact, snapshot, cancellationToken);
        var timestampUtc = DateTimeOffset.UtcNow;
        if (!HasContactSourceMaterial(context))
        {
            return new PendingContactResult(context, PendingContactStatus.NoSourceMaterial, null, timestampUtc);
        }

        var result = await contactEnricher.EnrichAsync(context, cancellationToken);
        if (result.Summary is null && result.Topics.Count == 0)
        {
            return new PendingContactResult(context, PendingContactStatus.EmptyResult, result, timestampUtc);
        }

        return new PendingContactResult(context, PendingContactStatus.Enriched, result, timestampUtc);
    }

    /// <summary>
    /// Serializes contact writes so the derived graph remains single-writer while agent calls overlap.
    /// </summary>
    private async Task CommitContactResultAsync(
        PendingContactResult pending, ContactProgress progress, IDictionary<string, int> stats, int totalCount,
        CancellationToken cancellationToken)
    {
        await commitGate.WaitAsync(cancellationToken);

        try
        {
            switch (pending.Status)
            {
                case PendingContactStatus.NoSourceMaterial:
                    await MarkContactEnrichmentCompleteAsync(pending.Context.Contact.Id, pending.TimestampUtc, cancellationToken);
                    progress.Skipped++;
                    IncrementStat(stats, "Contact:Skipped");
                    logger.LogInformation(
                        "Skipped contact {Contact} ({Completed}/{Total}) because no source material was available.",
                        pending.Context.Contact.ToDisplayString(),
                        progress.Processed + progress.Skipped,
                        totalCount);
                    break;
                case PendingContactStatus.EmptyResult:
                    await MarkContactEnrichmentCompleteAsync(pending.Context.Contact.Id, pending.TimestampUtc, cancellationToken);
                    progress.Skipped++;
                    IncrementStat(stats, "Contact:Empty");
                    logger.LogInformation(
                        "Skipped contact {Contact} ({Completed}/{Total}) because enrichment returned no summary or topics.",
                        pending.Context.Contact.ToDisplayString(),
                        progress.Processed + progress.Skipped,
                        totalCount);
                    break;
                case PendingContactStatus.Enriched:
                    await SaveContactEnrichmentAsync(
                        pending.Context.Contact.Id,
                        pending.Result?.Summary,
                        pending.Result?.Topics ?? [],
                        pending.TimestampUtc,
                        cancellationToken);
                    progress.Processed++;
                    IncrementStat(stats, "Contact");
                    IncrementStat(stats, $"Contact:{pending.Context.Contact.SourceKind}");
                    logger.LogInformation(
                        "Enriched contact {Contact} ({Processed}/{Total}).",
                        pending.Context.Contact.ToDisplayString(),
                        progress.Processed,
                        totalCount);
                    break;
            }
        }
        finally
        {
            commitGate.Release();
        }
    }

    /// <summary>
    /// Loads the raw and public-profile sources that feed one contact-enrichment prompt.
    /// </summary>
    private async Task<ContactEnrichmentContext> BuildContactContextAsync(ContactEntity contact, RawEnrichmentSnapshot snapshot, CancellationToken cancellationToken)
    {
        string? outlookContactId = GetIdentityValue(contact, "OutlookContactId");
        string? linkedInProfileUrl = GetIdentityValue(contact, "LinkedInProfileUrl");

        var rawOutlookContact = outlookContactId is null
            ? null
            : snapshot.Contacts.FirstOrDefault(candidate => string.Equals(candidate.ContactId, outlookContactId, StringComparison.Ordinal));
        var rawLinkedInConnection = linkedInProfileUrl is null
            ? null
            : snapshot.LinkedInConnections.FirstOrDefault(
                candidate =>
                    string.Equals(candidate.ProfileUrl, linkedInProfileUrl, StringComparison.OrdinalIgnoreCase));
        var linkedInPublicProfile = linkedInProfileUrl is null
            ? null
            : (await linkedInProfileClient.GetProfileAsync(linkedInProfileUrl, cancellationToken))?.Profile;

        return new ContactEnrichmentContext(contact, rawOutlookContact, rawLinkedInConnection, linkedInPublicProfile);
    }

    /// <summary>
    /// Saves one contact's enrichment output and replaces the topic/progress attributes as a unit.
    /// </summary>
    private async Task SaveContactEnrichmentAsync(
        string contactId, string? summary, IReadOnlyList<string> topics, DateTimeOffset timestampUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var contact = await dbContext.Contacts.SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken)
            ?? throw new InvalidOperationException($"Contact '{contactId}' was not found.");

        contact.ProcessingState = DerivedProcessingStates.Enriched;
        contact.Summary = summary;
        contact.LastUpdatedUtc = FormatUtc(timestampUtc);

        // Replace generated attributes in one transaction so retries never accumulate stale topics.
        await dbContext.ContactAttributes
            .Where(attribute => attribute.ContactId == contactId && (attribute.Type == "Topic" || attribute.Type == "LlmEnriched"))
            .ExecuteDeleteAsync(cancellationToken);

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await dbContext.ContactAttributes.AddAsync(
                new ContactAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    ContactId = contactId,
                    Type = "Topic",
                    Value = topic,
                    SourceMethod = "Llm",
                    Confidence = 0.9,
                    Evidence = null,
                    CreatedUtc = FormatUtc(timestampUtc),
                },
                cancellationToken);
        }

        await dbContext.ContactAttributes.AddAsync(
            new ContactAttributeEntity
            {
                Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                ContactId = contactId,
                Type = "LlmEnriched",
                Value = FormatUtc(timestampUtc),
                SourceMethod = "Llm",
                Confidence = 1.0,
                Evidence = null,
                CreatedUtc = FormatUtc(timestampUtc),
            },
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Marks one contact as complete in the contact-enrichment queue without changing its summary or attributes.
    /// </summary>
    private async Task MarkContactEnrichmentCompleteAsync(string contactId, DateTimeOffset timestampUtc, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts.SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken)
            ?? throw new InvalidOperationException($"Contact '{contactId}' was not found.");

        contact.ProcessingState = DerivedProcessingStates.Enriched;
        contact.LastUpdatedUtc = FormatUtc(timestampUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Records one contact failure under the same serialization gate used for successful writes.
    /// </summary>
    private async Task RecordContactFailureAsync(
        ContactEntity contact, Exception exception, ContactProgress progress, CancellationToken cancellationToken)
    {
        await commitGate.WaitAsync(cancellationToken);
        try
        {
            progress.Errors++;
            logger.LogError(exception, "Failed to enrich contact {Contact}", contact.ToDisplayString());
        }
        finally
        {
            commitGate.Release();
        }
    }

    /// <summary>
    /// Determines whether the contact has enough raw or public source material to justify an LLM pass.
    /// </summary>
    private static bool HasContactSourceMaterial(ContactEnrichmentContext context) =>
        !string.IsNullOrWhiteSpace(context.RawOutlookContact?.PersonalNotes) ||
        context.RawLinkedInConnection is not null ||
        context.LinkedInProfile is not null;

    /// <summary>
    /// Reads one identity value from a contact aggregate.
    /// </summary>
    private static string? GetIdentityValue(ContactEntity contact, string kind) =>
        contact.Identities
            .Where(identity => string.Equals(identity.Kind, kind, StringComparison.Ordinal))
            .OrderByDescending(identity => identity.IsPrimary)
            .ThenBy(identity => identity.CreatedUtc, StringComparer.Ordinal)
            .Select(identity => identity.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    #endregion

    #region Shared

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>
    /// Increments an integer counter in the per-run statistics map.
    /// </summary>
    private static void IncrementStat(IDictionary<string, int> stats, string key) =>
        stats[key] = stats.TryGetValue(key, out int current) ? current + 1 : 1;

    private int MaxConcurrentWorkers => Math.Max(1, options.Value.MaxConcurrentWorkers);

    private enum InteractionEnrichmentOutcome
    {
        Enriched,
        FilteredPrivate,
        FilteredIrrelevant,
        FilteredPrivateAndIrrelevant,
    }

    private sealed record InteractionStageStats(int Processed, int FilteredPrivate, int FilteredIrrelevant, int Errors);

    private sealed record ContactStageStats(int Processed, int Skipped, int Errors);

    private sealed record PendingInteractionResult(
        EnrichInteractionContext Context,
        ParsedSourceReference SourceRef,
        InteractionFilterResult FilterResult,
        IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> RawParticipants,
        InteractionEnricherResult? Enrichment,
        DateTimeOffset TimestampUtc);

    private sealed record PendingContactResult(
        ContactEnrichmentContext Context,
        PendingContactStatus Status,
        ContactEnricherResult? Result,
        DateTimeOffset TimestampUtc);

    private sealed class InteractionProgress
    {
        public int Processed { get; set; }

        public int FilteredPrivate { get; set; }

        public int FilteredIrrelevant { get; set; }

        public int Errors { get; set; }
    }

    private sealed class ContactProgress
    {
        public int Processed { get; set; }

        public int Skipped { get; set; }

        public int Errors { get; set; }
    }

    private enum PendingContactStatus
    {
        NoSourceMaterial,
        EmptyResult,
        Enriched,
    }

    #endregion
}
