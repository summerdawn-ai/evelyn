using System.Globalization;

using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts split email conversation windows into derived interactions and participations.
/// </summary>
public sealed class EmailInteractionConverter(IContactManager contactManager)
{
    /// <summary>
    /// Converts the supplied email conversation windows into derived interaction records.
    /// </summary>
    /// <param name="conversations">
    /// The split conversation windows to convert.
    /// </param>
    /// <param name="participants">
    /// The raw email participant rows.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    /// <returns>
    /// The created interaction records together with their participations.
    /// </returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(
        IReadOnlyCollection<SplitEmailConversation> conversations,
        IReadOnlyCollection<RawEmailParticipantRecord> participants, CancellationToken cancellationToken = default)
    {
        var participantsByMessage = participants
            .GroupBy(participant => participant.MessageId)
            .ToDictionary(group => group.Key, group => (
                IReadOnlyList<RawEmailParticipantRecord>)group.OrderBy(participant => participant.Ordinal).ToArray(),
                StringComparer.Ordinal);

        var results = new List<InteractionEntity>();

        foreach (
            var conversation in conversations.OrderBy(item => item.SourceReference, StringComparer.OrdinalIgnoreCase))
        {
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
                    if (ConvertHeuristics.IsSelf(participant.Address, participant.DisplayName))
                    {
                        continue;
                    }

                    if (
                        string.IsNullOrWhiteSpace(
                            participant.Address) && string.IsNullOrWhiteSpace(participant.DisplayName)
                    )
                    {
                        continue;
                    }

                    allExternalEntries.Add((participant.Address, participant.DisplayName));

                    string personKey = ConvertHeuristics.NormalizeName(participant.DisplayName);
                    if (personKey.Length == 0 && !string.IsNullOrWhiteSpace(participant.Address))
                    {
                        personKey = participant.Address.Trim().ToLowerInvariant();
                    }

                    if (personKey.Length > 0)
                    {
                        externalPeopleKeys.Add(personKey);
                    }

                    var resolution = await contactManager.ResolveOrCreateAsync(
                        participant.Address, participant.DisplayName, allowCreate: false,
                        cancellationToken: cancellationToken);

                    if (resolution is null)
                    {
                        continue;
                    }

                    UpsertBestResolution(resolvedContacts, resolution);
                    evidence.Add(resolution.Evidence);
                }
            }

            string? title = ConvertHeuristics.SummarizeSubjects(
                conversation.Messages.Select(message => message.Subject));
            if (resolvedContacts.Count == 0)
            {
                continue;
            }

            if (externalPeopleKeys.Count > 5)
            {
                continue;
            }

            if (allExternalEntries.Count > 0 &&
                allExternalEntries.All(entry => ConvertHeuristics.LooksAutomated(entry.Address, entry.DisplayName)))
            {
                continue;
            }

            string durationText = ConvertHeuristics.DescribeDaySpan(
                conversation.StartedAtUtc,
                conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {ConvertHeuristics.Pluralize(
                conversation.Messages.Count, "message")}";
            string description = title is null
                ? $"Email conversation across {durationText} and {messageText}"
                : $"Email thread '{title}' across {durationText} and {messageText}";

            string? derivedTitle = conversation.WindowSequence == 0 || title is null
                ? title
                : $"Continued email conversation: {title}";

            string persistedUtc = FormatUtc(DateTimeOffset.UtcNow);
            string interactionId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    ProcessingState = DerivedProcessingStates.Collated,
                    Type = "EmailConversation",
                    Title = derivedTitle,
                    Description = description,
                    Summary = null,
                    IsConfidential = false,
                    IsIrrelevant = false,
                    StartedAtUtc = conversation.StartedAtUtc,
                    EndedAtUtc = conversation.EndedAtUtc,
                    LocationText = null,
                    SourceReference = conversation.SourceReference,
                    CreatedUtc = persistedUtc,
                    LastUpdatedUtc = persistedUtc,
                    Participations = resolvedContacts.Values
                        .Select(
                            resolution => new ParticipationEntity
                            {
                                Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                                InteractionId = interactionId,
                                ContactId = resolution.Contact.Id,
                                LinkKind = "Participant",
                                SourceMethod = "Deterministic",
                                Confidence = resolution.Confidence,
                                Evidence = resolution.Evidence,
                                CreatedUtc = persistedUtc,
                                LastUpdatedUtc = persistedUtc,
                            })
                        .ToArray(),
                });
        }

        return results;
    }

    /// <summary>
    /// Keeps the highest-confidence resolution when multiple raw participants map to the same contact.
    /// </summary>
    private static void UpsertBestResolution(
        IDictionary<string, ContactResolutionResult> resolvedContacts, ContactResolutionResult candidate)
    {
        if (!resolvedContacts.TryGetValue(candidate.Contact.Id, out var current) ||
            candidate.Confidence > current.Confidence)
        {
            resolvedContacts[candidate.Contact.Id] = candidate;
        }
    }

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
