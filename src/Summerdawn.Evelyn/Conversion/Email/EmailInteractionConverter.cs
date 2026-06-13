using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts split email conversation windows into derived interactions and participations.
/// </summary>
public sealed class EmailInteractionConverter(IContactManager contactManager)
{
    /// <summary>
    /// Converts email conversation windows into interactions by resolving participants, dropping noisy windows, and emitting deterministic participations.
    /// </summary>
    /// <param name="conversations">The split conversation windows to convert.</param>
    /// <param name="participants">The raw email participant rows.</param>
    /// <param name="cancellationToken">Cancels interaction conversion.</param>
    /// <returns>The derived interactions with their deterministic participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(IReadOnlyCollection<SplitEmailConversation> conversations, IReadOnlyCollection<RawEmailParticipantRecord> participants, CancellationToken cancellationToken = default)
    {
        // Pre-index participants by message so each conversation window can resolve people without repeated scans.
        var participantsByMessage = participants
            .GroupBy(participant => participant.MessageId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RawEmailParticipantRecord>)group.OrderBy(participant => participant.Ordinal).ToArray(),
                StringComparer.Ordinal);

        var results = new List<InteractionEntity>();

        foreach (var conversation in conversations.OrderBy(item => item.SourceReference, StringComparer.OrdinalIgnoreCase))
        {
            // Accumulate resolved contacts, raw evidence, and de-duplicated external people before deciding whether this window is useful.
            var resolvedContacts = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);
            var evidence = new List<string>();
            var externalPeopleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allExternalEntries = new List<(string? Address, string? DisplayName)>();

            foreach (var message in conversation.Messages)
            {
                if (!participantsByMessage.TryGetValue(message.MessageId, out var messageParticipants))
                {
                    continue;
                }

                foreach (var participant in messageParticipants)
                {
                    if (ConversionHeuristics.IsSelf(participant.Address, participant.DisplayName))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(participant.Address) && string.IsNullOrWhiteSpace(participant.DisplayName))
                    {
                        continue;
                    }

                    allExternalEntries.Add((participant.Address, participant.DisplayName));

                    string personKey = ConversionHeuristics.NormalizeName(participant.DisplayName);
                    if (personKey.Length == 0 && !string.IsNullOrWhiteSpace(participant.Address))
                    {
                        personKey = participant.Address.Trim().ToLowerInvariant();
                    }

                    if (personKey.Length > 0)
                    {
                        externalPeopleKeys.Add(personKey);
                    }

                    var resolution = await contactManager.ResolveOrCreateAsync(
                        participant.Address, participant.DisplayName, null, DataSourceKind.EmailConversation, DataSourceMethod.Deterministic, allowCreate: false,
                        cancellationToken: cancellationToken);

                    if (resolution is null)
                    {
                        continue;
                    }

                    UpsertBestResolution(resolvedContacts, resolution);
                    evidence.Add(resolution.Evidence);
                }
            }

            string? title = ConversionHeuristics.SummarizeSubjects(conversation.Messages.Select(message => message.Subject));
            // Drop windows that resolved nobody, explode into too many people, or look entirely automated.
            if (resolvedContacts.Count == 0)
            {
                continue;
            }

            if (externalPeopleKeys.Count > 5)
            {
                continue;
            }

            if (allExternalEntries.Count > 0 && allExternalEntries.All(entry => ConversionHeuristics.LooksAutomated(entry.Address, entry.DisplayName)))
            {
                continue;
            }

            // Only now build the collated interaction payload that will be written to the derived graph.
            string durationText = ConversionHeuristics.DescribeDaySpan(conversation.StartedAtUtc, conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {ConversionHeuristics.Pluralize(conversation.Messages.Count, "message")}";
            string description = title is null
                ? $"Email conversation across {durationText} and {messageText}"
                : $"Email thread '{title}' across {durationText} and {messageText}";

            string? derivedTitle = conversation.WindowSequence == 0 || title is null
                ? title
                : $"Continued email conversation: {title}";

            string interactionId = Guid.NewGuid().ToString("D");
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    Type = InteractionType.EmailConversation,
                    Title = derivedTitle,
                    Description = description,
                    Summary = null,
                    IsConfidential = false,
                    IsIrrelevant = false,
                    StartedAtUtc = conversation.StartedAtUtc,
                    EndedAtUtc = conversation.EndedAtUtc,
                    NeedsEnrichment = true,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Built deterministically from an email conversation window.",
                    SourceReference = conversation.SourceReference,
                    Participations = resolvedContacts.Values
                        .Select(
                            resolution => new ParticipationEntity
                            {
                                Id = Guid.NewGuid().ToString("D"),
                                InteractionId = interactionId,
                                ContactId = resolution.Contact.Id,
                                SourceMethod = DataSourceMethod.Deterministic,
                                SourceKind = DataSourceKind.EmailConversation,
                                SourceConfidence = resolution.Confidence,
                                SourceEvidence = resolution.Evidence,
                            })
                        .ToArray(),
                });
        }

        return results;
    }

    /// <summary>
    /// Keeps the highest-confidence resolution when multiple raw participants map to the same contact.
    /// </summary>
    private static void UpsertBestResolution(IDictionary<string, ContactResolutionResult> resolvedContacts, ContactResolutionResult candidate)
    {
        if (!resolvedContacts.TryGetValue(candidate.Contact.Id, out var current) || candidate.Confidence > current.Confidence)
        {
            resolvedContacts[candidate.Contact.Id] = candidate;
        }
    }
}
