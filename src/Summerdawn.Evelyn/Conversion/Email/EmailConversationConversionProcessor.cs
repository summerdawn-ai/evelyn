using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts split email conversation windows into derived interactions and participations.
/// </summary>
public sealed class EmailConversationConversionProcessor(IContactManager contactManager, IInteractionFilter interactionFilter)
{
    private const int MaxResolvedParticipants = 5;

    /// <summary>
    /// Converts email conversation windows into interactions by resolving participants, dropping noisy windows, and emitting deterministic participations.
    /// </summary>
    /// <param name="conversations">The split conversation windows to convert.</param>
    /// <param name="cancellationToken">Cancels interaction conversion.</param>
    /// <returns>The derived interactions with their deterministic participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(IReadOnlyCollection<SplitEmailConversation> conversations, CancellationToken cancellationToken = default)
    {
        var results = new List<InteractionEntity>();

        foreach (var conversation in conversations.OrderBy(item => item.SourceReference, StringComparer.OrdinalIgnoreCase))
        {
            string? title = ConversionHeuristics.SummarizeSubjects(conversation.Messages.Select(message => message.Subject));
            string durationText = ConversionHeuristics.DescribeDaySpan(conversation.StartedAtUtc, conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {ConversionHeuristics.Pluralize(conversation.Messages.Count, "message")}";
            string description = title is null
                ? $"Email conversation across {durationText} and {messageText}"
                : $"Email thread '{title}' across {durationText} and {messageText}";
            var candidate = BuildCandidate(conversation, title, description);
            var filterResult = interactionFilter.Evaluate(candidate);
            if (filterResult.IsIrrelevant)
            {
                results.Add(BuildInteraction(conversation, title, description, [], needsEnrichment: false, isIrrelevant: true, filterResult.Reason));
                continue;
            }

            // Resolve only a bounded set of meaningful external people so modest group threads survive
            // without creating large numbers of throwaway participant identities during conversion.
            var resolvedParticipantIdentities = new Dictionary<string, ContactIdentityEntity>(StringComparer.OrdinalIgnoreCase);
            foreach (var participant in SelectParticipantsToResolve(interactionFilter.GetMeaningfulParticipants(candidate)))
            {
                var identity = await contactManager.GetOrCreateInteractionParticipantIdentityAsync(
                    participant.Address,
                    participant.Name,
                    DataSourceKind.EmailConversation,
                    DataSourceMethod.Deterministic,
                    cancellationToken);
                if (identity is null)
                {
                    continue;
                }

                resolvedParticipantIdentities[identity.Id] = identity;
            }

            results.Add(BuildInteraction(conversation, title, description, resolvedParticipantIdentities.Values, needsEnrichment: true, isIrrelevant: false, null));
        }

        return results;
    }

    /// <summary>
    /// Builds the provider-neutral candidate inspected by deterministic conversion filters.
    /// </summary>
    private static InteractionFilterCandidate BuildCandidate(SplitEmailConversation conversation, string? title, string description)
    {
        var participants = new List<InteractionFilterParticipant>();
        int sortOrder = 0;

        foreach (var message in conversation.Messages)
        {
            participants.Add(new InteractionFilterParticipant(message.SenderAddress ?? message.FromAddress, message.SenderName ?? message.FromName, null, true, sortOrder++));
            foreach (var participant in message.Participants.OrderBy(participant => participant.Ordinal))
            {
                participants.Add(new InteractionFilterParticipant(participant.Address, participant.DisplayName, null, false, sortOrder++));
            }
        }

        return new InteractionFilterCandidate(InteractionType.EmailConversation, DataSourceKind.EmailConversation, title, description, participants);
    }

    /// <summary>
    /// Selects at most a small set of meaningful participants so deterministic conversion stays bounded on group mail.
    /// </summary>
    private static IReadOnlyList<InteractionFilterParticipant> SelectParticipantsToResolve(IReadOnlyList<InteractionFilterParticipant> meaningfulParticipants) => meaningfulParticipants
        .GroupBy(GetParticipantKey, StringComparer.OrdinalIgnoreCase)
        .Select(
            group =>
            {
                var representative = group
                    .OrderByDescending(participant => participant.IsSender)
                    .ThenBy(participant => participant.SortOrder)
                    .First();
                return new
                {
                    Participant = representative with
                    {
                        Name = group.Select(participant => ConversionHeuristics.NormalizeWhitespace(participant.Name)).FirstOrDefault(name => name is not null),
                        Address = group.Select(participant => ConversionHeuristics.NormalizeWhitespace(participant.Address)).FirstOrDefault(address => address is not null),
                    },
                    Count = group.Count(),
                    HasSender = group.Any(participant => participant.IsSender),
                    FirstSeen = group.Min(participant => participant.SortOrder),
                };
            })
        .OrderByDescending(item => item.Count)
        .ThenByDescending(item => item.HasSender)
        .ThenBy(item => item.FirstSeen)
        .Take(MaxResolvedParticipants)
        .Select(item => item.Participant)
        .ToArray();

    /// <summary>
    /// Builds the persisted interaction row once the deterministic keep decision is known.
    /// </summary>
    private static InteractionEntity BuildInteraction(SplitEmailConversation conversation, string? title, string description,
        IEnumerable<ContactIdentityEntity> participantIdentities, bool needsEnrichment, bool isIrrelevant, string? filterExplanation)
    {
        string? derivedTitle = conversation.WindowSequence == 0 || title is null ? title : $"Continued email conversation: {title}";
        string interactionId = Guid.NewGuid().ToString("D");
        string sourceEvidence = filterExplanation is null
            ? "Built deterministically from an email conversation window."
            : $"Built deterministically from an email conversation window. Filtered during conversion: {filterExplanation}";

        return new InteractionEntity
        {
            Id = interactionId,
            Type = InteractionType.EmailConversation,
            Title = derivedTitle,
            Description = description,
            IsIrrelevant = isIrrelevant,
            StartedAtUtc = conversation.StartedAtUtc,
            EndedAtUtc = conversation.EndedAtUtc,
            NeedsEnrichment = needsEnrichment,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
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
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = identity.SourceEvidence,
                    })
                .ToArray(),
        };
    }

    /// <summary>
    /// Builds the stable participant key used to de-duplicate repeated addresses across a thread.
    /// </summary>
    private static string GetParticipantKey(InteractionFilterParticipant participant)
    {
        string address = (ConversionHeuristics.NormalizeWhitespace(participant.Address) ?? string.Empty).ToLowerInvariant();
        if (address.Length > 0)
        {
            return $"email:{address}";
        }

        string name = ConversionHeuristics.NormalizeName(participant.Name);
        return name.Length == 0 ? string.Empty : $"name:{name}";
    }
}
