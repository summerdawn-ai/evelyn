using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Coordinates stage-three enrichment for derived interactions and contacts.
/// </summary>
public sealed class EnrichService(
    IEvelynDerivedRepository derivedRepository,
    IEvelynCleanRepository cleanRepository,
    InteractionFilter filter,
    InteractionPromptBuilder interactionPromptBuilder,
    InteractionEnricher interactionEnricher,
    IContactManager contactManager,
    ILinkedInProfileClient linkedInProfileClient,
    ContactEnricher contactEnricher,
    IOptions<EvelynOptions> options,
    ILogger<EnrichService> logger) : IDisposable
{
    /// <summary>
    /// Runs the stage-three enrichment pipeline over derived interactions first and contacts afterwards.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A summary of the enrichment run.</returns>
    public async Task<EnrichRunResult> RunAsync(
        string? rawDatabasePath = null,
        CancellationToken cancellationToken = default)
    {
        string effectiveRawDatabasePath = rawDatabasePath ?? options.Value.Enrichment.RawDatabasePath;
        var snapshot = await cleanRepository.LoadRawEnrichmentSnapshotAsync(
            effectiveRawDatabasePath,
            cancellationToken);

        await contactManager.InitializeAsync(cancellationToken);

        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var interactionStats = await EnrichInteractionsAsync(snapshot, stats, cancellationToken);
        var contactStats = await EnrichContactsAsync(snapshot, stats, cancellationToken);

        return new EnrichRunResult(
            interactionStats.Processed,
            interactionStats.FilteredPrivate,
            interactionStats.FilteredIrrelevant,
            contactStats.Processed,
            contactStats.Skipped,
            interactionStats.Errors + contactStats.Errors,
            stats);
    }

    /// <summary>
    /// Disposes the owned agent wrapper components.
    /// </summary>
    public void Dispose()
    {
        filter.Dispose();
        interactionEnricher.Dispose();
        contactEnricher.Dispose();
    }

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all collated interactions.
    /// </summary>
    private async Task<InteractionStageStats> EnrichInteractionsAsync(
        RawEnrichmentSnapshot snapshot,
        IDictionary<string, int> stats,
        CancellationToken cancellationToken)
    {
        var interactions = await derivedRepository.LoadInteractionsForEnrichmentAsync(
            DerivedProcessingStates.Collated,
            cancellationToken);

        int processed = 0;
        int filteredPrivate = 0;
        int filteredIrrelevant = 0;
        int errors = 0;

        foreach (var context in interactions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceRef = SourceReferenceParser.TryParse(context.Interaction.SourceReference);
            if (sourceRef is null)
            {
                continue;
            }

            try
            {
                var outcome = await EnrichInteractionAsync(context, sourceRef, snapshot, cancellationToken);
                switch (outcome)
                {
                    case InteractionEnrichmentOutcome.FilteredPrivate:
                        processed++;
                        filteredPrivate++;
                        IncrementStat(stats, $"Filtered:{sourceRef.InteractionType}");
                        break;
                    case InteractionEnrichmentOutcome.FilteredIrrelevant:
                        processed++;
                        filteredIrrelevant++;
                        IncrementStat(stats, $"Filtered:{sourceRef.InteractionType}");
                        break;
                    case InteractionEnrichmentOutcome.FilteredPrivateAndIrrelevant:
                        processed++;
                        filteredPrivate++;
                        filteredIrrelevant++;
                        IncrementStat(stats, $"Filtered:{sourceRef.InteractionType}");
                        break;
                    case InteractionEnrichmentOutcome.Enriched:
                        processed++;
                        IncrementStat(stats, sourceRef.InteractionType);
                        break;
                }
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(ex, "Failed to enrich interaction {InteractionId}", context.Interaction.Id);
            }
        }

        return new InteractionStageStats(processed, filteredPrivate, filteredIrrelevant, errors);
    }

    /// <summary>
    /// Enriches one interaction and persists its filter, participant, and summary updates.
    /// </summary>
    private async Task<InteractionEnrichmentOutcome> EnrichInteractionAsync(
        EnrichInteractionContext context,
        ParsedSourceReference sourceRef,
        RawEnrichmentSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        string filterPrompt = interactionPromptBuilder.BuildFilterPrompt(context, sourceRef, snapshot);
        var filterResult = await filter.FilterAsync(filterPrompt, sourceRef.InteractionType, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (filterResult.IsPrivate || filterResult.IsIrrelevant)
        {
            await derivedRepository.UpdateInteractionFilterAsync(
                context.Interaction.Id,
                filterResult.IsPrivate,
                filterResult.IsIrrelevant,
                DerivedProcessingStates.Filtered,
                now,
                cancellationToken);

            return filterResult switch
            {
                { IsPrivate: true, IsIrrelevant: true } => InteractionEnrichmentOutcome.FilteredPrivateAndIrrelevant,
                { IsPrivate: true } => InteractionEnrichmentOutcome.FilteredPrivate,
                _ => InteractionEnrichmentOutcome.FilteredIrrelevant,
            };
        }

        var rawParticipants = interactionPromptBuilder.ExtractRawParticipants(sourceRef, snapshot);
        var linkedContactIds = new HashSet<string>(context.LinkedContactIds, StringComparer.Ordinal);
        string[] knownNames =
        [
            .. context.LinkedContactNames,
            .. rawParticipants
                .Select(participant => participant.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!),
        ];

        var deterministicParticipations = await BuildDeterministicParticipationsAsync(
            context.Interaction.Id,
            rawParticipants,
            linkedContactIds,
            cancellationToken);
        if (deterministicParticipations.Count > 0)
        {
            await derivedRepository.AddParticipationsAsync(deterministicParticipations, cancellationToken);
        }

        var enrichment = await interactionEnricher.EnrichAsync(context, sourceRef, snapshot, cancellationToken);
        var suggestedParticipations = await BuildSuggestedParticipationsAsync(
            context.Interaction.Id,
            enrichment.SuggestedContacts,
            knownNames,
            linkedContactIds,
            cancellationToken);
        if (suggestedParticipations.Count > 0)
        {
            await derivedRepository.AddParticipationsAsync(suggestedParticipations, cancellationToken);
        }

        await derivedRepository.SaveInteractionEnrichmentAsync(
            context.Interaction.Id,
            enrichment.Summary,
            enrichment.Topics,
            DerivedProcessingStates.Enriched,
            now,
            cancellationToken);

        return InteractionEnrichmentOutcome.Enriched;
    }

    /// <summary>
    /// Runs the contact-enrichment pass after interaction enrichment has finished creating candidate contacts.
    /// </summary>
    private async Task<ContactStageStats> EnrichContactsAsync(
        RawEnrichmentSnapshot snapshot,
        IDictionary<string, int> stats,
        CancellationToken cancellationToken)
    {
        var contacts = await derivedRepository.LoadContactsForEnrichmentAsync(cancellationToken);
        int processed = 0;
        int skipped = 0;
        int errors = 0;

        foreach (var contact in contacts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var context = await BuildContactContextAsync(contact, snapshot, cancellationToken);
                if (!HasContactSourceMaterial(context))
                {
                    skipped++;
                    IncrementStat(stats, "Contact:Skipped");
                    continue;
                }

                var result = await contactEnricher.EnrichAsync(context, cancellationToken);
                if (result.Summary is null && result.Topics.Count == 0)
                {
                    skipped++;
                    IncrementStat(stats, "Contact:Empty");
                    continue;
                }

                await derivedRepository.SaveContactEnrichmentAsync(
                    contact.Id,
                    result.Summary,
                    result.Topics,
                    DateTimeOffset.UtcNow,
                    cancellationToken);

                processed++;
                IncrementStat(stats, "Contact");
                IncrementStat(stats, $"Contact:{contact.SourceKind}");
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(ex, "Failed to enrich contact {ContactId}", contact.Id);
            }
        }

        return new ContactStageStats(processed, skipped, errors);
    }

    /// <summary>
    /// Loads the raw and public-profile sources that feed one contact-enrichment prompt.
    /// </summary>
    private async Task<ContactEnrichmentContext> BuildContactContextAsync(
        ContactRecordWithIdentities contact,
        RawEnrichmentSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        string? outlookContactId = GetIdentityValue(contact, "OutlookContactId");
        string? linkedInProfileUrl = GetIdentityValue(contact, "LinkedInProfileUrl");

        var rawOutlookContact = outlookContactId is null
            ? null
            : snapshot.Contacts.FirstOrDefault(candidate => string.Equals(candidate.ContactId, outlookContactId, StringComparison.Ordinal));
        var rawLinkedInConnection = linkedInProfileUrl is null
            ? null
            : snapshot.LinkedInConnections.FirstOrDefault(candidate => string.Equals(candidate.ProfileUrl, linkedInProfileUrl, StringComparison.OrdinalIgnoreCase));
        var linkedInPublicProfile = linkedInProfileUrl is null
            ? null
            : (await linkedInProfileClient.GetProfileAsync(linkedInProfileUrl, cancellationToken))?.Profile;

        return new ContactEnrichmentContext(
            contact,
            rawOutlookContact,
            rawLinkedInConnection,
            linkedInPublicProfile);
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
    private static string? GetIdentityValue(ContactRecordWithIdentities contact, string kind) =>
        contact.Identities
            .Where(identity => string.Equals(identity.Kind, kind, StringComparison.Ordinal))
            .OrderByDescending(identity => identity.IsPrimary)
            .ThenBy(identity => identity.CreatedAtUtc, StringComparer.Ordinal)
            .Select(identity => identity.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>
    /// Resolves directly observable raw participants into deterministic participation rows.
    /// </summary>
    private async Task<List<ParticipationRecord>> BuildDeterministicParticipationsAsync(
        string interactionId,
        IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> rawParticipants,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationRecord>();
        var now = DateTimeOffset.UtcNow;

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
                ParticipationRecord.Create(
                    interactionId,
                    resolution.Contact.Id,
                    "Participant",
                    "Deterministic",
                    resolution.Confidence,
                    evidence,
                    now));
        }

        return participations;
    }

    /// <summary>
    /// Turns agent-suggested contacts into participation rows after duplicate suppression.
    /// </summary>
    private async Task<List<ParticipationRecord>> BuildSuggestedParticipationsAsync(
        string interactionId,
        IReadOnlyList<SuggestedContact> suggestedContacts,
        IReadOnlyList<string> knownNames,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationRecord>();
        var now = DateTimeOffset.UtcNow;

        foreach (var suggestedContact in suggestedContacts)
        {
            if (NameOverlaps(suggestedContact.Name, knownNames))
            {
                continue;
            }

            var resolution = await contactManager.ResolveOrCreateAsync(
                null,
                suggestedContact.Name,
                null,
                allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            participations.Add(
                ParticipationRecord.Create(
                    interactionId,
                    resolution.Contact.Id,
                    "Participant",
                    "Llm",
                    resolution.Confidence,
                    ConvertHeuristics.BestNonEmpty(
                        suggestedContact.Evidence,
                        $"Suggested by interaction enrichment for '{suggestedContact.Name}'."),
                    now));
        }

        return participations;
    }

    /// <summary>
    /// Appends the raw participant hint to the contact-resolution evidence when one is available.
    /// </summary>
    private static string BuildDeterministicEvidence(
        (string? Address, string? Name, string? LinkedInProfileUrl) participant,
        string resolutionEvidence)
    {
        string? participantHint = ConvertHeuristics.BestNonEmpty(participant.Name, participant.Address, participant.LinkedInProfileUrl);
        return participantHint is null
            ? resolutionEvidence
            : $"{resolutionEvidence} Source participant: {participantHint}.";
    }

    /// <summary>
    /// Increments an integer counter in the per-run statistics map.
    /// </summary>
    private static void IncrementStat(IDictionary<string, int> stats, string key) =>
        stats[key] = stats.TryGetValue(key, out int current) ? current + 1 : 1;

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

    private enum InteractionEnrichmentOutcome
    {
        Enriched,
        FilteredPrivate,
        FilteredIrrelevant,
        FilteredPrivateAndIrrelevant,
    }

    private sealed record InteractionStageStats(
        int Processed,
        int FilteredPrivate,
        int FilteredIrrelevant,
        int Errors);

    private sealed record ContactStageStats(
        int Processed,
        int Skipped,
        int Errors);
}
