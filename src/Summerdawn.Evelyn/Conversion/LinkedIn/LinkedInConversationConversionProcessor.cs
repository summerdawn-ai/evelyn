using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.JsonHelper;
using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts split LinkedIn conversation windows into derived interactions and participations.
/// </summary>
public sealed class LinkedInConversationConversionProcessor(IContactManager contactManager, IInteractionFilter interactionFilter)
{
    /// <summary>
    /// Converts LinkedIn conversation windows into interactions by resolving sender and recipient contacts and keeping the strongest match per contact.
    /// </summary>
    /// <param name="conversations">The split LinkedIn conversation windows to convert.</param>
    /// <param name="cancellationToken">Cancels interaction conversion.</param>
    /// <returns>The derived interactions with their deterministic participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(IReadOnlyCollection<SplitLinkedInConversation> conversations, CancellationToken cancellationToken = default)
    {
        var results = new List<InteractionEntity>();

        foreach (var conversation in conversations.OrderBy(item => item.SourceReference, StringComparer.OrdinalIgnoreCase))
        {
            string? sourceTitle = InteractionHelper.SummarizeSubjects(conversation.Messages.Select(message => message.ConversationTitle ?? message.Subject));
            string durationText = InteractionHelper.DescribeDaySpan(conversation.StartedAtUtc, conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {Pluralize(conversation.Messages.Count, "message")}";
            var candidate = BuildCandidate(conversation, sourceTitle, durationText, messageText);
            var filterResult = interactionFilter.Evaluate(candidate);
            if (filterResult.IsIrrelevant)
            {
                results.Add(BuildInteraction(conversation, sourceTitle, durationText, messageText, [], needsEnrichment: false, isIrrelevant: true, filterResult.Reason));
                continue;
            }

            // LinkedIn conversations are usually one-to-one, but the filter still strips self aliases and anonymous
            // placeholders before any interaction-participant identities are created.
            var resolvedParticipantIdentities = new Dictionary<string, ContactIdentityEntity>(StringComparer.OrdinalIgnoreCase);
            foreach (var participant in SelectParticipantsToResolve(interactionFilter.GetMeaningfulParticipants(candidate)))
            {
                var identity = await contactManager.GetOrCreateInteractionParticipantIdentityAsync(
                    participant.LinkedInProfileUrl,
                    participant.Name,
                    DataSourceKind.LinkedInConversation,
                    DataSourceMethod.Deterministic,
                    cancellationToken);
                if (identity is null)
                {
                    continue;
                }

                resolvedParticipantIdentities[identity.Id] = identity;
            }

            string namesText = string.Join(", ", SelectDisplayNames(interactionFilter.GetMeaningfulParticipants(candidate)));
            string description = sourceTitle is null
                ? $"LinkedIn conversation with {namesText} across {durationText} and {messageText}"
                : $"LinkedIn conversation '{sourceTitle}' with {namesText} across {durationText} and {messageText}";
            results.Add(BuildInteraction(conversation, sourceTitle, durationText, messageText, resolvedParticipantIdentities.Values, needsEnrichment: true, isIrrelevant: false, null));
        }

        return results;
    }

    /// <summary>
    /// Builds the provider-neutral candidate inspected by deterministic conversion filters.
    /// </summary>
    private static InteractionFilterCandidate BuildCandidate(SplitLinkedInConversation conversation, string? sourceTitle, string durationText, string messageText)
    {
        var participants = new List<InteractionFilterParticipant>();
        int sortOrder = 0;

        foreach (var message in conversation.Messages)
        {
            participants.Add(new InteractionFilterParticipant(null, message.FromName, message.SenderProfileUrl, true, sortOrder++));

            string[] recipientUrls = ParseAndCleanStringArray(message.RecipientProfileUrlsJson);
            if (recipientUrls.Length == 0)
            {
                participants.Add(new InteractionFilterParticipant(null, message.ToName, null, false, sortOrder++));
                continue;
            }

            foreach (string recipientUrl in recipientUrls)
            {
                participants.Add(new InteractionFilterParticipant(null, message.ToName, recipientUrl, false, sortOrder++));
            }
        }

        string description = sourceTitle is null
            ? $"LinkedIn conversation across {durationText} and {messageText}"
            : $"LinkedIn conversation '{sourceTitle}' across {durationText} and {messageText}";
        return new InteractionFilterCandidate(InteractionType.LinkedInConversation, DataSourceKind.LinkedInConversation, sourceTitle, description, participants);
    }

    /// <summary>
    /// De-duplicates repeated LinkedIn participants before contact identities are resolved.
    /// </summary>
    private static IReadOnlyList<InteractionFilterParticipant> SelectParticipantsToResolve(IReadOnlyList<InteractionFilterParticipant> meaningfulParticipants) => meaningfulParticipants
        .GroupBy(GetParticipantKey, StringComparer.OrdinalIgnoreCase)
        .Select(group => group.OrderByDescending(participant => participant.IsSender).ThenBy(participant => participant.SortOrder).First())
        .ToArray();

    /// <summary>
    /// Builds the sorted participant name list used in the deterministic description text.
    /// </summary>
    private static IReadOnlyList<string> SelectDisplayNames(IReadOnlyList<InteractionFilterParticipant> meaningfulParticipants) => meaningfulParticipants
        .Select(participant => NormalizeWhitespace(participant.Name))
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Select(name => name!)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>
    /// Builds the persisted interaction row once the deterministic keep decision is known.
    /// </summary>
    private static InteractionEntity BuildInteraction(SplitLinkedInConversation conversation, string? sourceTitle, string durationText, string messageText,
        IEnumerable<ContactIdentityEntity> participantIdentities, bool needsEnrichment, bool isIrrelevant, string? filterExplanation)
    {
        string namesText = string.Join(", ", participantIdentities.Select(identity => identity.DisplayName).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase));
        string description = sourceTitle is null
            ? $"LinkedIn conversation with {namesText} across {durationText} and {messageText}"
            : $"LinkedIn conversation '{sourceTitle}' with {namesText} across {durationText} and {messageText}";
        string? derivedTitle = conversation.WindowSequence == 0 || sourceTitle is null ? sourceTitle : $"Continued LinkedIn conversation: {sourceTitle}";
        string interactionId = Guid.NewGuid().ToString("D");
        string sourceEvidence = filterExplanation is null
            ? "Built deterministically from a LinkedIn conversation window."
            : $"Built deterministically from a LinkedIn conversation window. Filtered during conversion: {filterExplanation}";

        return new InteractionEntity
        {
            Id = interactionId,
            Type = InteractionType.LinkedInConversation,
            Title = derivedTitle,
            Description = description,
            IsIrrelevant = isIrrelevant,
            StartedAtUtc = DateTime.ParseUtcish(conversation.StartedAtUtc),
            EndedAtUtc = DateTime.ParseUtcish(conversation.EndedAtUtc),
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConversation,
            SourceConfidence = 1.0,
            SourceEvidence = sourceEvidence,
            SourceReference = conversation.SourceReference,
            Participations = participantIdentities
                .Select(
                    identity => new ParticipationEntity
                    {
                        Id = Guid.NewGuid().ToString("D"),
                        InteractionId = interactionId,
                        ContactIdentityId = identity.Id,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = identity.SourceEvidence,
                    })
                .ToArray(),
        };
    }

    /// <summary>
    /// Builds the stable participant key used to collapse repeated LinkedIn people across one thread.
    /// </summary>
    private static string GetParticipantKey(InteractionFilterParticipant participant)
    {
        string url = (NormalizeWhitespace(participant.LinkedInProfileUrl) ?? string.Empty).ToLowerInvariant();
        if (url.Length > 0)
        {
            return $"linkedin:{url}";
        }

        string name = IdentityHelper.GetNameKey(participant.Name);
        return name.Length == 0 ? string.Empty : $"name:{name}";
    }
}
