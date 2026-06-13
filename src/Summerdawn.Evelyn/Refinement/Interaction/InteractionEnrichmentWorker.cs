using System.Globalization;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Runs the stage-three pipeline for one interaction: reloads raw context, filters privacy and relevance, resolves participants, and persists enrichment output.
/// </summary>
public sealed class InteractionEnrichmentWorker(EvelynDerivedDbContext dbContext, IInteractionRawContentLoader rawContentLoader, InteractionFilter filter, InteractionEnricher interactionEnricher, IContactManager contactManager, ILogger<InteractionEnrichmentWorker> logger)
{
    /// <summary>
    /// Processes one interaction work item and returns whether it was enriched, filtered, skipped, or failed.
    /// </summary>
    public async Task<InteractionWorkResult> RunAsync(string interactionId, SemaphoreSlim mutationGate, CancellationToken cancellationToken = default)
    {
        // Load the tracked interaction aggregate up front because the worker mutates the interaction itself,
        // and the existing participations are also needed later to suppress duplicate contact links.
        var interaction = await dbContext.Interactions
            .Include(candidate => candidate.Participations)
            .ThenInclude(participation => participation.Contact)
            .SingleOrDefaultAsync(candidate => candidate.Id == interactionId, cancellationToken);
        if (interaction is null)
        {
            logger.LogWarning("Interaction {InteractionId} was not found for enrichment.", interactionId);
            return new InteractionWorkResult(InteractionWorkStatus.Error, null);
        }

        // The source reference tells us which raw record to reload and which source-specific prompt path to use.
        // If it is malformed, the worker cannot recover enough context to continue.
        var sourceReference = SourceReferenceParser.TryParse(interaction.SourceKind, interaction.SourceReference);
        if (sourceReference is null)
        {
            logger.LogDebug("Skipping interaction {InteractionId} because its source reference could not be parsed.", interaction.Id);
            return new InteractionWorkResult(InteractionWorkStatus.Skipped, null);
        }

        try
        {
            // Reload the raw source content for just this interaction, then let the filter decide whether it is
            // worth enriching at all. This keeps the expensive agent call and any contact mutations off the path
            // for confidential or irrelevant items.
            var rawContent = await rawContentLoader.LoadAsync(sourceReference, cancellationToken);
            var filterResult = await filter.FilterAsync(interaction, rawContent, interaction.Type, cancellationToken);
            var now = DateTimeOffset.UtcNow;

            if (filterResult.IsPrivate || filterResult.IsIrrelevant)
            {
                // Filtered interactions only update their own flags and eligibility marker, so they can be saved
                // immediately without entering the serialized mutation section below.
                interaction.IsConfidential = filterResult.IsPrivate;
                interaction.IsIrrelevant = filterResult.IsIrrelevant;
                interaction.NeedsEnrichment = false;
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Processed interaction {Interaction} as {Outcome}.", interaction.ToDisplayString(), DescribeFilteredOutcome(filterResult));
                return new InteractionWorkResult(
                    filterResult switch
                    {
                        { IsPrivate: true, IsIrrelevant: true } => InteractionWorkStatus.FilteredPrivateAndIrrelevant,
                        { IsPrivate: true } => InteractionWorkStatus.FilteredPrivate,
                        _ => InteractionWorkStatus.FilteredIrrelevant,
                    },
                    interaction.Type);
            }

            // Keep track of everyone we already know about from existing links and directly observed raw
            // participants. The later agent suggestions are compared against this set so we do not create
            // duplicate participations for the same person under slightly different names.
            var rawParticipants = rawContent.ParticipantCandidates;
            string[] linkedContactNames = InteractionPromptHelper.GetLinkedContactNames(interaction);
            var linkedContactIds = new HashSet<string>(InteractionPromptHelper.GetLinkedContactIds(interaction), StringComparer.Ordinal);
            string[] knownNames =
            [
                .. linkedContactNames,
                .. rawParticipants
                    .Select(participant => participant.Name)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Select(name => name!),
            ];

            // Run the enrichment agent before taking the mutation gate. The agent call is the slow part, and
            // keeping it outside the critical section lets other workers continue resolving/saving in parallel.
            var enrichment = await interactionEnricher.EnrichAsync(interaction, rawContent, cancellationToken);

            // Contact resolution and the final writes are serialized because they mutate shared contact state
            // and interaction links. Inside the gate, this worker turns raw participants and agent suggestions
            // into participations, then commits the interaction summary/topics as one coherent update.
            await mutationGate.WaitAsync(cancellationToken);
            try
            {
                var deterministicParticipations = await BuildDeterministicParticipationsAsync(
                    interaction.Id,
                    rawParticipants,
                    interaction.SourceKind,
                    linkedContactIds,
                    contactManager,
                    cancellationToken);
                if (deterministicParticipations.Count > 0)
                {
                    await AddParticipationsAsync(deterministicParticipations, cancellationToken);
                }

                if (SupportsSuggestedParticipations(interaction.Type))
                {
                    var suggestedParticipations = await BuildSuggestedParticipationsAsync(
                        interaction.Id,
                        enrichment.SuggestedContacts,
                        interaction.SourceKind,
                        knownNames,
                        linkedContactIds,
                        contactManager,
                        cancellationToken);
                    if (suggestedParticipations.Count > 0)
                    {
                        await AddParticipationsAsync(suggestedParticipations, cancellationToken);
                    }
                }

                await SaveInteractionEnrichmentAsync(
                    interaction.Id,
                    enrichment.Summary,
                    enrichment.Topics,
                    linkedContactIds,
                    cancellationToken);
            }
            finally
            {
                mutationGate.Release();
            }

            logger.LogInformation("Processed interaction {Interaction} as Enriched.", interaction.ToDisplayString());
            return new InteractionWorkResult(InteractionWorkStatus.Enriched, interaction.Type);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to enrich interaction {Interaction}", interaction.ToDisplayString());
            return new InteractionWorkResult(InteractionWorkStatus.Error, interaction.Type);
        }
    }

    /// <summary>
    /// Resolves directly observable raw participants into deterministic participation rows.
    /// </summary>
    private async Task<List<ParticipationEntity>> BuildDeterministicParticipationsAsync(string interactionId,
        IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> rawParticipants, DataSourceKind sourceKind, ISet<string> linkedContactIds,
        IContactManager contactManager, CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationEntity>();

        foreach (var rawParticipant in rawParticipants)
        {
            var resolution = await contactManager.ResolveOrCreateAsync(
                rawParticipant.Address,
                rawParticipant.Name,
                rawParticipant.LinkedInProfileUrl,
                sourceKind,
                DataSourceMethod.Deterministic,
                allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            participations.Add(
                new ParticipationEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    InteractionId = interactionId,
                    ContactId = resolution.Contact.Id,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = sourceKind,
                    SourceConfidence = resolution.Confidence,
                    SourceEvidence = BuildDeterministicEvidence(rawParticipant, resolution.Evidence),
                });
        }

        return participations;
    }

    /// <summary>
    /// Turns agent-suggested contacts into participation rows after duplicate suppression.
    /// </summary>
    private async Task<List<ParticipationEntity>> BuildSuggestedParticipationsAsync(string interactionId, IReadOnlyList<SuggestedContact> suggestedContacts,
        DataSourceKind sourceKind, IReadOnlyList<string> knownNames, ISet<string> linkedContactIds, IContactManager contactManager, CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationEntity>();

        foreach (var suggestedContact in suggestedContacts)
        {
            if (ConversionHeuristics.LooksLikeWeakSuggestedContactName(suggestedContact.Name))
            {
                continue;
            }

            if (NameOverlaps(suggestedContact.Name, knownNames))
            {
                continue;
            }

            var resolution = await contactManager.ResolveOrCreateAsync(null, suggestedContact.Name, null, sourceKind, DataSourceMethod.Llm, allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            participations.Add(
                new ParticipationEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    InteractionId = interactionId,
                    ContactId = resolution.Contact.Id,
                    SourceMethod = DataSourceMethod.Llm,
                    SourceKind = sourceKind,
                    SourceConfidence = resolution.Confidence,
                    SourceEvidence = ConversionHeuristics.BestNonEmpty(suggestedContact.Evidence, $"Suggested by interaction enrichment for '{suggestedContact.Name}'."),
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
                    participation.SourceMethod,
                })
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var pendingEntities = participations
            .Where(participation => !existingKeys.Contains(new
            {
                participation.InteractionId,
                participation.ContactId,
                participation.SourceMethod,
            }))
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
    /// Saves one interaction's enrichment output, updates downstream contact rollup flags, and replaces the topic attributes as a unit.
    /// </summary>
    private async Task SaveInteractionEnrichmentAsync(string interactionId, string? summary, IReadOnlyList<string> topics, ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var interaction = await dbContext.Interactions.SingleOrDefaultAsync(candidate => candidate.Id == interactionId, cancellationToken)
            ?? throw new InvalidOperationException($"Interaction '{interactionId}' was not found.");

        interaction.Summary = summary;
        interaction.IsConfidential = false;
        interaction.IsIrrelevant = false;
        interaction.NeedsEnrichment = false;

        if (linkedContactIds.Count > 0)
        {
            string[] contactIds = linkedContactIds.OrderBy(contactId => contactId, StringComparer.Ordinal).ToArray();
            await dbContext.Contacts
                .Where(candidate => contactIds.Contains(candidate.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.NeedsRollup, true), cancellationToken);
        }

        // Replace generated attributes in one transaction so retries never accumulate stale topics.
        await dbContext.InteractionAttributes
            .Where(attribute => attribute.InteractionId == interactionId
                && attribute.SourceKind == DataSourceKind.InteractionEnrichment
                && attribute.SourceMethod == DataSourceMethod.Llm)
            .ExecuteDeleteAsync(cancellationToken);

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await dbContext.InteractionAttributes.AddAsync(
                new InteractionAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    InteractionId = interactionId,
                    Type = AttributeType.Topic,
                    Value = topic,
                    Relation = "about",
                    ObservedUtc = interaction.StartedAtUtc is null ? null : DateTime.Parse(interaction.StartedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
                    Stability = AttributeStability.Transient,
                    SourceKind = DataSourceKind.InteractionEnrichment,
                    SourceMethod = DataSourceMethod.Llm,
                    SourceEvidence = null,
                    SourceConfidence = 0.9,
                },
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Appends the raw participant hint to the contact-resolution evidence when one is available.
    /// </summary>
    private static string BuildDeterministicEvidence((string? Address, string? Name, string? LinkedInProfileUrl) participant, string resolutionEvidence)
    {
        string? participantHint = ConversionHeuristics.BestNonEmpty(participant.Name, participant.Address, participant.LinkedInProfileUrl);
        return participantHint is null
            ? resolutionEvidence
            : $"{resolutionEvidence} Source participant: {participantHint}.";
    }

    /// <summary>
    /// Checks whether a suggested name overlaps an already known participant by normalized full name, or by first/last token when one side is single-part.
    /// </summary>
    private static bool NameOverlaps(string? suggestedName, IReadOnlyList<string> knownNames)
    {
        if (string.IsNullOrWhiteSpace(suggestedName))
        {
            return false;
        }

        foreach (string knownName in knownNames)
        {
            string suggestedNormalized = ConversionHeuristics.NormalizeName(suggestedName);
            string knownNormalized = ConversionHeuristics.NormalizeName(knownName);
            if (suggestedNormalized.Length == 0 || knownNormalized.Length == 0)
            {
                continue;
            }

            if (string.Equals(suggestedNormalized, knownNormalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string[] suggestedTokens = suggestedNormalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] knownTokens = knownNormalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (suggestedTokens.Length == 1 && knownTokens.Contains(suggestedTokens[0], StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            if (knownTokens.Length == 1 && suggestedTokens.Contains(knownTokens[0], StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether an interaction type is allowed to add agent-suggested participations.
    /// </summary>
    private static bool SupportsSuggestedParticipations(InteractionType interactionType) =>
        interactionType == InteractionType.CalendarEvent;

    private static string DescribeFilteredOutcome(InteractionFilterResult filterResult) =>
        filterResult switch
        {
            { IsPrivate: true, IsIrrelevant: true } => "FilteredPrivateAndIrrelevant",
            { IsPrivate: true } => "FilteredPrivate",
            { IsIrrelevant: true } => "FilteredIrrelevant",
            _ => "Filtered",
        };

    /// <summary>
    /// Represents the worker outcome for one interaction.
    /// </summary>
    public sealed record InteractionWorkResult(InteractionWorkStatus Status, InteractionType? InteractionType);

    /// <summary>
    /// Specifies the worker outcome for one interaction.
    /// </summary>
    public enum InteractionWorkStatus
    {
        /// <summary>
        /// Indicates that the interaction was reviewed but skipped.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the interaction was enriched successfully.
        /// </summary>
        Enriched,

        /// <summary>
        /// Indicates that the interaction was filtered because it was private.
        /// </summary>
        FilteredPrivate,

        /// <summary>
        /// Indicates that the interaction was filtered because it was irrelevant.
        /// </summary>
        FilteredIrrelevant,

        /// <summary>
        /// Indicates that the interaction was filtered for both privacy and irrelevance.
        /// </summary>
        FilteredPrivateAndIrrelevant,

        /// <summary>
        /// Indicates that the interaction work item failed.
        /// </summary>
        Error,
    }
}
