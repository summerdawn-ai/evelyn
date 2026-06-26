using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Loads raw LinkedIn messages and incrementally upserts derived LinkedIn-conversation interactions.
/// </summary>
public sealed class LinkedInConversationConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    LinkedInConversationSplitter linkedInConversationSplitter, LinkedInConversationConversionProcessor linkedInConversationConversionProcessor,
    ILogger<LinkedInConversationConversionWorker> logger)
{
    public async Task<(int SourceMessageCount, int ConversationCount, int CreatedInteractionCount, int UpdatedInteractionCount, int SkippedInteractionCount)> RunAsync(
        CancellationToken cancellationToken = default)
    {
        // Load raw LinkedIn messages and split them into inactivity-bounded conversation windows.
        var linkedInMessages = await rawRepository.LoadLinkedInMessagesAsync(cancellationToken);
        var linkedInConversations = linkedInConversationSplitter.Split(linkedInMessages);
        logger.LogInformation(
            "Processing {ConversationCount} LinkedIn conversations from {MessageCount} raw messages.",
            linkedInConversations.Count,
            linkedInMessages.Count);

        // Load existing derived interactions so the extender can decide skip, extend, or insert per conversation.
        var existingInteractions = await LoadExistingInteractionsAsync(cancellationToken);
        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;

        foreach (var conversation in linkedInConversations)
        {
            // Ask the extender whether this conversation should be skipped, merged into an earlier window, or inserted as new.
            var plan = LinkedInConversationExtender.PlanConversation(conversation, existingInteractions);
            if (plan.Status == LinkedInConversationExtender.ConversationPlanStatus.Skip)
            {
                logger.LogDebug("Skipping LinkedIn conversation {SourceReference} because the extender requested a skip.", conversation.SourceReference);
                skippedCount++;
                continue;
            }

            // The extender may return an adjusted window that extends an earlier stored interaction; otherwise convert the incoming conversation as-is.
            var window = plan.Window ?? conversation;
            var convertedInteractions = await linkedInConversationConversionProcessor.ConvertAsync([window], cancellationToken);
            if (convertedInteractions.Count == 0)
            {
                logger.LogDebug("Skipping LinkedIn conversation {SourceReference} because conversion produced no interaction.", window.SourceReference);
                skippedCount++;
                continue;
            }

            var converted = convertedInteractions[0];

            // Deterministic filtering removes noise such as anonymous or sponsored LinkedIn inbox threads before it can create dangling identities.
            if (converted.IsIrrelevant)
            {
                logger.LogDebug(
                    "Skipping LinkedIn interaction {InteractionId} from source {SourceReference} because deterministic conversion filtered it: {Reason}",
                    converted.Id,
                    converted.SourceReference,
                    converted.SourceEvidence);
                skippedCount++;
                continue;
            }

            // No target means this is a new conversation window; persist it and register it so later iterations can see it.
            if (plan.Target is null)
            {
                logger.LogDebug("Creating LinkedIn interaction {InteractionId} from source {SourceReference}.", converted.Id, converted.SourceReference);
                await dbContext.Interactions.AddAsync(converted, cancellationToken);
                var createdWindow = LinkedInConversationExtender.TryCreateExistingWindow(converted);
                if (createdWindow is not null)
                {
                    existingInteractions.Add(createdWindow);
                }
                createdCount++;
                continue;
            }

            // Update path: load the tracked existing interaction and refresh its conversion-owned state while preserving refinement output.
            var trackedExisting = await dbContext.Interactions
                .Include(interaction => interaction.Participations)
                .SingleAsync(interaction => interaction.Id == plan.Target.InteractionId, cancellationToken);
            logger.LogDebug("Updating LinkedIn interaction {InteractionId} from source {SourceReference}.", trackedExisting.Id, trackedExisting.SourceReference);
            UpdateExistingInteraction(trackedExisting, converted, window);

            // Keep the in-memory extender window in sync with the persisted source reference and bounds so subsequent iterations see the updated state.
            plan.Target.SourceReference = trackedExisting.SourceReference;
            plan.Target.StartedAtUtc = DateTimeOffset.ParseUtcish(window.StartedAtUtc) ?? plan.Target.StartedAtUtc;
            plan.Target.EndedAtUtc = DateTimeOffset.ParseUtcish(window.EndedAtUtc) ?? plan.Target.EndedAtUtc;
            updatedCount++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation(
            "Finished LinkedIn conversation conversion: created {CreatedCount}, updated {UpdatedCount}, skipped {SkippedCount}.",
            createdCount,
            updatedCount,
            skippedCount);

        return (linkedInMessages.Count, linkedInConversations.Count, createdCount, updatedCount, skippedCount);
    }

    /// <summary>
    /// Loads existing LinkedIn-conversation interactions and parses their stored window bounds for the extender.
    /// </summary>
    private async Task<List<LinkedInConversationExtender.ExistingConversationWindow>> LoadExistingInteractionsAsync(CancellationToken cancellationToken)
    {
        var interactions = await dbContext.Interactions
            .Where(interaction => interaction.SourceKind == DataSourceKind.LinkedInConversation)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return interactions
            .Select(LinkedInConversationExtender.TryCreateExistingWindow)
            .Where(item => item is not null)
            .Select(item => item!)
            .ToList();
    }

    /// <summary>
    /// Replaces conversion-owned deterministic state on an existing interaction while preserving refinement-owned summaries and filtering flags.
    /// </summary>
    private void UpdateExistingInteraction(InteractionEntity existing, InteractionEntity converted, SplitLinkedInConversation window)
    {
        existing.StartedAtUtc = window.StartedAtUtc;
        existing.EndedAtUtc = window.EndedAtUtc;
        existing.SourceReference = window.SourceReference;
        existing.IsConfidential = converted.IsConfidential;
        existing.IsIrrelevant = converted.IsIrrelevant;
        existing.NeedsEnrichment = converted.NeedsEnrichment;
        existing.SourceMethod = converted.SourceMethod;
        existing.SourceKind = converted.SourceKind;
        existing.SourceConfidence = converted.SourceConfidence;
        existing.SourceEvidence = converted.SourceEvidence;
        // Conversation windows do not have an authoritative change key, so clear any stale token that an older model might have persisted.
        existing.SourceVersion = null;

        existing.Title = converted.Title;
        existing.Description = converted.Description;

        MergeDeterministicParticipations(existing, converted.Participations);
    }

    /// <summary>
    /// Reconciles deterministic participations against the desired set: removes stale identities, updates kept identities, and adds new ones.
    /// </summary>
    private void MergeDeterministicParticipations(InteractionEntity existing, ICollection<ParticipationEntity> desiredParticipations)
    {
        var existingByIdentityId = existing.Participations
            .Where(participation => participation.SourceMethod == DataSourceMethod.Deterministic)
            .GroupBy(participation => participation.ContactIdentityId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderBy(participation => participation.CreatedUtc).ToList(), StringComparer.Ordinal);
        var desiredIdentityIds = desiredParticipations
            .Select(participation => participation.ContactIdentityId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var stale in existing.Participations
                     .Where(participation => participation.SourceMethod == DataSourceMethod.Deterministic)
                     .Where(participation => !desiredIdentityIds.Contains(participation.ContactIdentityId))
                     .ToList())
        {
            dbContext.Participations.Remove(stale);
        }

        foreach (var desired in desiredParticipations)
        {
            if (existingByIdentityId.TryGetValue(desired.ContactIdentityId, out var matching))
            {
                var kept = matching[0];
                kept.SourceConfidence = desired.SourceConfidence;
                kept.SourceEvidence = desired.SourceEvidence;
                foreach (var duplicate in matching.Skip(1))
                {
                    dbContext.Participations.Remove(duplicate);
                }

                continue;
            }

            desired.InteractionId = existing.Id;
            existing.Participations.Add(desired);
        }
    }
}
