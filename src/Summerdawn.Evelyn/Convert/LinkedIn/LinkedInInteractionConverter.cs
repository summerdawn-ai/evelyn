using System.Globalization;

using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts split LinkedIn conversation windows into derived interactions and participations.
/// </summary>
public sealed class LinkedInInteractionConverter(IContactManager contactManager)
{
    /// <summary>
    /// Converts the supplied LinkedIn conversation windows into derived interaction records.
    /// </summary>
    /// <param name="conversations">The split LinkedIn conversation windows to convert.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created interaction records together with their participations.</returns>
    public async Task<IReadOnlyList<InteractionEntity>> ConvertAsync(
        IReadOnlyCollection<SplitLinkedInConversation> conversations,
        CancellationToken cancellationToken = default)
    {
        var results = new List<InteractionEntity>();

        foreach (var conversation in conversations.OrderBy(item => item.SourceReference, StringComparer.OrdinalIgnoreCase))
        {
            var resolvedContacts = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);
            var externalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var message in conversation.Messages)
            {
                var senderResolution = await contactManager.ResolveOrCreateAsync(
                    null,
                    message.FromName,
                    message.SenderProfileUrl,
                    allowCreate: false,
                    cancellationToken);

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
                        var recipientResolution = await contactManager.ResolveOrCreateAsync(
                            null,
                            message.ToName,
                            recipientUrl,
                            allowCreate: false,
                            cancellationToken);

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
                    var recipientResolution = await contactManager.ResolveOrCreateAsync(
                        null,
                        message.ToName,
                        null,
                        allowCreate: false,
                        cancellationToken);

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

            string? sourceTitle = ConvertHeuristics.SummarizeSubjects(
                conversation.Messages.Select(message => message.ConversationTitle ?? message.Subject));
            string namesText = string.Join(", ", externalNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            string durationText = ConvertHeuristics.DescribeDaySpan(conversation.StartedAtUtc, conversation.EndedAtUtc);
            string messageText = $"{conversation.Messages.Count} {ConvertHeuristics.Pluralize(conversation.Messages.Count, "message")}";
            string description = sourceTitle is null
                ? $"LinkedIn conversation with {namesText} across {durationText} and {messageText}"
                : $"LinkedIn conversation '{sourceTitle}' with {namesText} across {durationText} and {messageText}";

            string? derivedTitle = conversation.WindowSequence == 0 || sourceTitle is null
                ? sourceTitle
                : $"Continued LinkedIn conversation: {sourceTitle}";

            string persistedUtc = FormatUtc(DateTimeOffset.UtcNow);
            string interactionId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            results.Add(
                new InteractionEntity
                {
                    Id = interactionId,
                    ProcessingState = DerivedProcessingStates.Collated,
                    Type = "LinkedInConversation",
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
    /// Keeps the strongest resolved contact match when several LinkedIn rows point at the same contact.
    /// </summary>
    private static void UpsertBestResolution(
        IDictionary<string, ContactResolutionResult> resolvedContacts,
        ContactResolutionResult candidate)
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
