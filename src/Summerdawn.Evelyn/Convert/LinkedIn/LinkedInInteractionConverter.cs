using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts split LinkedIn conversation windows into derived interactions and participations.
/// </summary>
public sealed class LinkedInInteractionConverter(IContactManager contactManager)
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
            // Gather the strongest resolved contacts across sender and recipient roles before building the interaction.
            var resolvedContacts = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);
            var externalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var message in conversation.Messages)
            {
                var senderResolution = await contactManager.ResolveOrCreateAsync(null, message.FromName, message.SenderProfileUrl, DataSourceKind.LinkedInConversation,
                    DataSourceMethod.Deterministic, allowCreate: false, cancellationToken);

                if (senderResolution is not null)
                {
                    UpsertBestResolution(resolvedContacts, senderResolution);
                    if (!string.IsNullOrWhiteSpace(message.FromName))
                    {
                        externalNames.Add(message.FromName);
                    }
                }

                string[] recipientUrls = ConvertHeuristics.ParseStringArray(message.RecipientProfileUrlsJson);
                if (recipientUrls.Length > 0)
                {
                    foreach (string recipientUrl in recipientUrls)
                    {
                        var recipientResolution = await contactManager.ResolveOrCreateAsync(null, message.ToName, recipientUrl,
                            DataSourceKind.LinkedInConversation, DataSourceMethod.Deterministic, allowCreate: false, cancellationToken);

                        if (recipientResolution is null)
                        {
                            continue;
                        }

                        UpsertBestResolution(resolvedContacts, recipientResolution);
                        if (!string.IsNullOrWhiteSpace(message.ToName))
                        {
                            externalNames.Add(message.ToName);
                        }
                    }
                }
                else
                {
                    var recipientResolution = await contactManager.ResolveOrCreateAsync(null, message.ToName, null, DataSourceKind.LinkedInConversation,
                        DataSourceMethod.Deterministic, allowCreate: false, cancellationToken);

                    if (recipientResolution is not null)
                    {
                        UpsertBestResolution(resolvedContacts, recipientResolution);
                        if (!string.IsNullOrWhiteSpace(message.ToName))
                        {
                            externalNames.Add(message.ToName);
                        }
                    }
                }
            }

            if (resolvedContacts.Count == 0)
            {
                continue;
            }

            // Derive the human-facing title and description only after the kept participant set is known.
            string? sourceTitle = ConvertHeuristics.SummarizeSubjects(conversation.Messages.Select(message => message.ConversationTitle ?? message.Subject));
            string namesText = string.Join(", ", externalNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            string durationText = ConvertHeuristics.DescribeDaySpan(conversation.StartedAtUtc, conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {ConvertHeuristics.Pluralize(conversation.Messages.Count, "message")}";
            string description = sourceTitle is null
                ? $"LinkedIn conversation with {namesText} across {durationText} and {messageText}"
                : $"LinkedIn conversation '{sourceTitle}' with {namesText} across {durationText} and {messageText}";

            string? derivedTitle = conversation.WindowSequence == 0 || sourceTitle is null
                ? sourceTitle
                : $"Continued LinkedIn conversation: {sourceTitle}";

            string interactionId = Guid.NewGuid().ToString("D");
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    ProcessingState = ProcessingState.Collated,
                    Type = InteractionType.LinkedInConversation,
                    Title = derivedTitle,
                    Description = description,
                    Summary = null,
                    IsConfidential = false,
                    IsIrrelevant = false,
                    StartedAtUtc = conversation.StartedAtUtc,
                    EndedAtUtc = conversation.EndedAtUtc,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.LinkedInConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Built deterministically from a LinkedIn conversation window.",
                    SourceReference = conversation.SourceReference,
                    Participations = resolvedContacts.Values
                        .Select(
                            resolution => new ParticipationEntity
                            {
                                Id = Guid.NewGuid().ToString("D"),
                                InteractionId = interactionId,
                                ContactId = resolution.Contact.Id,
                                SourceMethod = DataSourceMethod.Deterministic,
                                SourceKind = DataSourceKind.LinkedInConversation,
                                SourceConfidence = resolution.Confidence,
                                SourceEvidence = resolution.Evidence,
                            })
                        .ToArray(),
                });
        }

        return results;
    }

    /// <summary>
    /// Keeps the strongest resolved contact match when several LinkedIn rows point at the same contact.
    /// </summary>
    private static void UpsertBestResolution(IDictionary<string, ContactResolutionResult> resolvedContacts, ContactResolutionResult candidate)
    {
        if (!resolvedContacts.TryGetValue(candidate.Contact.Id, out var current) || candidate.Confidence > current.Confidence)
        {
            resolvedContacts[candidate.Contact.Id] = candidate;
        }
    }

}
