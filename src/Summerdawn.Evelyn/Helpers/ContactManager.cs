using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Serializes interaction-identity lookup and creation against the derived store.
/// </summary>
internal sealed class ContactManager(EvelynDerivedDbContext dbContext, IUserIdentityHelper userIdentityHelper) : IContactManager, IAsyncDisposable
{
    // Serialize this manager's lookups and writes; the gate does not coordinate other instances or DbContext users.
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
    {
        string? normalizedParticipantValue = NormalizeInteractionParticipantValue(participantValue);

        // Skip processing for user identities and automated participants.
        if (userIdentityHelper.IsUserIdentity(normalizedParticipantValue, displayName, normalizedParticipantValue) || IdentityHeuristics.LooksAutomated(normalizedParticipantValue, displayName))
        {
            return null;
        }

        string? storedDisplayName = NormalizeWhitespace(displayName);
        string normalizedDisplayName = NormalizeInteractionDisplayName(storedDisplayName);

        await gate.WaitAsync(cancellationToken);

        try
        {
            // Participant identities preserve source-era names, so reuse requires both the value and normalized name.
            // Prefer a resolved match when equivalent name variants already exist; null values also match by name.
            var matchingParticipantIdentities = await dbContext.ContactIdentities
                .Where(identity => identity.Type == ContactIdentityType.InteractionParticipant)
                .Where(identity => normalizedParticipantValue == null ? identity.Value == null : identity.Value == normalizedParticipantValue)
                .OrderBy(identity => identity.ContactId == null ? 1 : 0)
                .ThenBy(identity => identity.Id)
                .ToListAsync(cancellationToken);

            // Attempt to find an exact match for the interaction participant identity based on the normalized display name.
            var exactInteractionIdentity = matchingParticipantIdentities.FirstOrDefault(
                identity => NormalizeInteractionDisplayName(identity.DisplayName) == normalizedDisplayName);
            if (exactInteractionIdentity is not null)
            {
                return exactInteractionIdentity;
            }

            // Attempt to inherit the contact ID from an existing identity with the same participant value.
            string? inheritedContactId = null;
            if (normalizedParticipantValue is not null)
            {
                // Inherit from any identity type only when the value identifies one distinct contact.
                // Two results are enough to detect ambiguity; leave identities with multiple matching contacts unresolved for deduplication.
                var matchingContactIds = await dbContext.ContactIdentities
                    .Where(identity => identity.Value == normalizedParticipantValue)
                    .Select(identity => identity.ContactId)
                    .Where(contactId => !string.IsNullOrWhiteSpace(contactId))
                    .Distinct()
                    .Take(2)
                    .ToListAsync(cancellationToken);
                if (matchingContactIds.Count == 1)
                {
                    inheritedContactId = matchingContactIds[0];
                }
            }

            // Build the evidence string for the new interaction participant identity.
            string evidence = BuildInteractionParticipantEvidence(sourceKind, normalizedParticipantValue, storedDisplayName, matchingParticipantIdentities.Count > 0);

            var identity = new ContactIdentityEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                ContactId = inheritedContactId,
                DisplayName = storedDisplayName,
                Type = ContactIdentityType.InteractionParticipant,
                Value = normalizedParticipantValue,
                SourceMethod = sourceMethod,
                SourceKind = sourceKind,
                SourceConfidence = inheritedContactId is null ? 0.85 : 0.98,
                SourceEvidence = evidence,
            };

            await dbContext.ContactIdentities.AddAsync(identity, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            return identity;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ContactIdentityEntity?> GetOrCreateInteractionMentionIdentityAsync(string interactionId, string? displayName, string? evidence,
        DataSourceKind sourceKind, DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
    {
        string? storedDisplayName = NormalizeWhitespace(displayName);

        // Skip processing if the display name is null or looks like a weak suggested contact name.
        if (storedDisplayName is null || IdentityHeuristics.LooksLikeWeakSuggestedContactName(storedDisplayName))
        {
            return null;
        }

        string mentionDisplayName = storedDisplayName;
        string normalizedDisplayName = NormalizeInteractionDisplayName(mentionDisplayName);

        await gate.WaitAsync(cancellationToken);

        try
        {
            // Retrieve all existing interaction mention identities for the given interaction ID.
            var matchingIdentities = await dbContext.ContactIdentities
                .Where(identity => identity.Type == ContactIdentityType.InteractionMention)
                .Where(identity => identity.Participations.Any(participation => participation.InteractionId == interactionId))
                .OrderBy(identity => identity.Id)
                .ToListAsync(cancellationToken);

            // Attempt to find an existing identity that matches the normalized display name within the same interaction.
            var existingIdentity = matchingIdentities.FirstOrDefault(
                identity => NormalizeInteractionDisplayName(identity.DisplayName) == normalizedDisplayName);
            if (existingIdentity is not null)
            {
                return existingIdentity;
            }

            // New mentions stay unresolved until contact deduplication evaluates their interaction evidence.
            var identity = new ContactIdentityEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                DisplayName = mentionDisplayName,
                Type = ContactIdentityType.InteractionMention,
                SourceMethod = sourceMethod,
                SourceKind = sourceKind,
                SourceConfidence = 0.6,
                SourceEvidence = BuildInteractionMentionEvidence(mentionDisplayName, evidence),
            };

            await dbContext.ContactIdentities.AddAsync(identity, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return identity;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        gate.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Normalizes interaction display names so participant and mention identities compare consistently.
    /// </summary>
    private static string NormalizeInteractionDisplayName(string? displayName)
    {
        string normalized = NormalizeWhitespace(displayName) ?? string.Empty;
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        return IdentityHeuristics.LooksLikeHumanDisplayName(normalized)
            ? IdentityHelper.GetNameKey(normalized)
            : normalized.ToLowerInvariant();
    }

    /// <summary>
    /// Normalizes the stable interaction-participant value so emails and URLs can be matched consistently.
    /// </summary>
    private static string? NormalizeInteractionParticipantValue(string? participantValue)
    {
        string normalized = NormalizeWhitespace(participantValue) ?? string.Empty;
        if (normalized.Length == 0)
        {
            return null;
        }

        return IdentityHeuristics.LooksLikeEmailAddress(normalized) || IdentityHeuristics.LooksLikeUrl(normalized)
            ? normalized.ToLowerInvariant()
            : normalized;
    }

    /// <summary>
    /// Builds the provenance explanation for a newly created interaction-participant identity.
    /// </summary>
    private static string BuildInteractionParticipantEvidence(DataSourceKind sourceKind, string? normalizedParticipantValue, string? displayName, bool hasSiblingWithSameValue)
    {
        if (normalizedParticipantValue is null)
        {
            return sourceKind == DataSourceKind.LinkedInConversation
                ? $"Created interaction participant identity for LinkedIn conversation participant '{displayName ?? string.Empty}' with no profile URL available."
                : $"Created interaction participant identity for participant '{displayName ?? string.Empty}' with no durable value available.";
        }

        return hasSiblingWithSameValue
            ? $"Created sibling interaction participant identity for value '{normalizedParticipantValue}' and display name '{displayName ?? string.Empty}'."
            : $"Created interaction participant identity for value '{normalizedParticipantValue}'.";
    }

    /// <summary>
    /// Builds the provenance explanation for a newly created interaction-mention identity.
    /// </summary>
    private static string BuildInteractionMentionEvidence(string displayName, string? evidence)
    {
        string? normalizedEvidence = NormalizeWhitespace(evidence);
        return normalizedEvidence is null
            ? $"Created interaction mention identity for '{displayName}'."
            : $"Created interaction mention identity for '{displayName}' from evidence '{normalizedEvidence}'.";
    }
}
