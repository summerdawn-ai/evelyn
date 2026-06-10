using System.Globalization;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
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
    ILogger<EnrichService> logger) : IDisposable
{
    /// <summary>
    /// Runs the stage-three enrichment pipeline over derived interactions first and contacts afterwards.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="cancellationToken">Cancels the enrichment run.</param>
    /// <returns>A summary of the enrichment run.</returns>
    public async Task<EnrichRunResult> RunAsync(string? rawDatabasePath = null, CancellationToken cancellationToken = default)
    {
        int startingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);
        int startingContactCount = await CountRemainingContactsAsync(cancellationToken);
        var snapshot = rawDatabasePath is null
            ? await rawRepository.LoadRawEnrichmentSnapshotAsync(cancellationToken)
            : await rawRepositoryFactory(rawDatabasePath).LoadRawEnrichmentSnapshotAsync(cancellationToken);

        logger.LogInformation("Starting stage-three enrichment for {InteractionCount} unenriched interactions and {ContactCount} unenriched contacts.", startingInteractionCount, startingContactCount);
        await contactManager.InitializeAsync(cancellationToken);

        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var interactionStats = await EnrichInteractionsAsync(snapshot, stats, cancellationToken);
        var contactStats = await EnrichContactsAsync(snapshot, stats, cancellationToken);
        int remainingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);
        int remainingContactCount = await CountRemainingContactsAsync(cancellationToken);

        var result = new EnrichRunResult(
            interactionStats.Processed, interactionStats.FilteredPrivate, interactionStats.FilteredIrrelevant,
            contactStats.Processed, contactStats.Skipped, interactionStats.Errors + contactStats.Errors, stats);

        const string completionMessage =
            "Finished stage-three enrichment with {Processed} processed interactions, "
            + "{ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, "
            + "{RemainingInteractions} interactions remaining, and {RemainingContacts} contacts remaining.";
        logger.LogInformation(completionMessage, result.Processed, result.ContactsProcessed, result.ContactsSkipped, result.Errors, remainingInteractionCount, remainingContactCount);

        return result;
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

        int processed = 0;
        int filteredPrivate = 0;
        int filteredIrrelevant = 0;
        int errors = 0;

        // --- Process each interaction independently so failures remain isolated.
        foreach (var interaction in interactions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var context = new EnrichInteractionContext(interaction, interaction.Participations.Select(participation => participation.Contact.DisplayName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                interaction.Participations
                    .Select(participation => participation.ContactId)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray());

            var sourceRef = SourceReferenceParser.TryParse(context.Interaction.SourceReference);
            if (sourceRef is null)
            {
                // Unparseable source references cannot be enriched safely, so leave them untouched.
                logger.LogDebug("Skipping interaction {InteractionId} because its source reference could not be parsed.", interaction.Id);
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

                logger.LogInformation("Processed interaction {Interaction} ({Processed}/{Total}) as {Outcome}.", context.Interaction.ToDisplayString(), processed, interactions.Count, outcome);
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(ex, "Failed to enrich interaction {Interaction}", context.Interaction.ToDisplayString());
            }
        }

        logger.LogInformation("Finished interaction enrichment with {Processed} processed interactions, {FilteredPrivate} private filters, "
            + "{FilteredIrrelevant} irrelevant filters, {Errors} errors, and {Remaining} interactions remaining.", processed, filteredPrivate, filteredIrrelevant, errors, interactions.Count - processed);

        return new InteractionStageStats(processed, filteredPrivate, filteredIrrelevant, errors);
    }

    /// <summary>
    /// Enriches one interaction and persists its filter, participant, and summary updates.
    /// </summary>
    private async Task<InteractionEnrichmentOutcome> EnrichInteractionAsync(
        EnrichInteractionContext context, ParsedSourceReference sourceRef, RawEnrichmentSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        // --- Run the fast privacy and relevance gate before doing any enrichment work.
        string filterPrompt = interactionPromptBuilder.BuildFilterPrompt(context, sourceRef, snapshot);
        var filterResult = await filter.FilterAsync(filterPrompt, sourceRef.InteractionType, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (filterResult.IsPrivate || filterResult.IsIrrelevant)
        {
            var interaction = await dbContext.Interactions.SingleOrDefaultAsync(candidate => candidate.Id == context.Interaction.Id, cancellationToken)
                ?? throw new InvalidOperationException($"Interaction '{context.Interaction.Id}' was not found.");
            interaction.IsConfidential = filterResult.IsPrivate;
            interaction.IsIrrelevant = filterResult.IsIrrelevant;
            interaction.ProcessingState = DerivedProcessingStates.Filtered;
            interaction.LastUpdatedUtc = FormatUtc(now);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            return filterResult switch
            {
                { IsPrivate: true, IsIrrelevant: true } => InteractionEnrichmentOutcome.FilteredPrivateAndIrrelevant,
                { IsPrivate: true } => InteractionEnrichmentOutcome.FilteredPrivate,
                _ => InteractionEnrichmentOutcome.FilteredIrrelevant,
            };
        }

        // --- Attach directly observable participants before considering model suggestions.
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
            await AddParticipationsAsync(deterministicParticipations, cancellationToken);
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
            await AddParticipationsAsync(suggestedParticipations, cancellationToken);
        }

        // --- Persist the interaction summary and topic attributes as one atomic update.
        await SaveInteractionEnrichmentAsync(
            context.Interaction.Id, enrichment.Summary, enrichment.Topics, DerivedProcessingStates.Enriched, now,
            cancellationToken);

        return InteractionEnrichmentOutcome.Enriched;
    }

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

        int processed = 0;
        int skipped = 0;
        int errors = 0;

        // --- Enrich each contact independently so one failure does not stop the batch.
        foreach (var contact in contacts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var context = await BuildContactContextAsync(contact, snapshot, cancellationToken);
                if (!HasContactSourceMaterial(context))
                {
                    // Skip empty contacts rather than generating low-signal summaries from no evidence.
                    await MarkContactEnrichmentCompleteAsync(contact.Id, DateTimeOffset.UtcNow, cancellationToken);
                    skipped++;
                    IncrementStat(stats, "Contact:Skipped");
                    logger.LogInformation("Skipped contact {Contact} ({Completed}/{Total}) because no source material was available.", contact.ToDisplayString(), processed + skipped, contacts.Count);
                    continue;
                }

                var result = await contactEnricher.EnrichAsync(context, cancellationToken);
                if (result.Summary is null && result.Topics.Count == 0)
                {
                    await MarkContactEnrichmentCompleteAsync(contact.Id, DateTimeOffset.UtcNow, cancellationToken);
                    skipped++;
                    IncrementStat(stats, "Contact:Empty");
                    logger.LogInformation("Skipped contact {Contact} ({Completed}/{Total}) because enrichment returned no summary or topics.", contact.ToDisplayString(), processed + skipped, contacts.Count);
                    continue;
                }

                await SaveContactEnrichmentAsync(contact.Id, result.Summary, result.Topics, DateTimeOffset.UtcNow, cancellationToken);

                processed++;
                IncrementStat(stats, "Contact");
                IncrementStat(stats, $"Contact:{contact.SourceKind}");
                logger.LogInformation("Enriched contact {Contact} ({Processed}/{Total}).", contact.ToDisplayString(), processed, contacts.Count);
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(ex, "Failed to enrich contact {Contact}", contact.ToDisplayString());
            }
        }

        logger.LogInformation("Finished contact enrichment with {Processed} processed contacts, {Skipped} skipped contacts, "
            + "{Errors} errors, and {Remaining} contacts remaining.", processed, skipped, errors, contacts.Count - processed - skipped);

        return new ContactStageStats(processed, skipped, errors);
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

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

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

    /// <summary>
    /// Counts the interactions that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingInteractionsAsync(CancellationToken cancellationToken) =>
        dbContext.Interactions.CountAsync(
            interaction => interaction.ProcessingState == DerivedProcessingStates.Collated,
            cancellationToken);

    /// <summary>
    /// Counts the contacts that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(
            contact => contact.ProcessingState == DerivedProcessingStates.Provisional,
            cancellationToken);

    private enum InteractionEnrichmentOutcome
    {
        Enriched,
        FilteredPrivate,
        FilteredIrrelevant,
        FilteredPrivateAndIrrelevant,
    }

    private sealed record InteractionStageStats(int Processed, int FilteredPrivate, int FilteredIrrelevant, int Errors);

    private sealed record ContactStageStats(int Processed, int Skipped, int Errors);
}
