using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn;

/// <summary>
/// Serializes interaction-identity lookup and creation against the derived store.
/// </summary>
public sealed class ContactManager(EvelynDerivedDbContext dbContext) : IContactManager, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
    {
        string? normalizedParticipantValue = NormalizeInteractionParticipantValue(participantValue);
        if (normalizedParticipantValue is not null &&
            (ConversionHeuristics.IsSelf(address: normalizedParticipantValue, displayName: displayName, profileUrl: normalizedParticipantValue) ||
             ConversionHeuristics.LooksAutomated(normalizedParticipantValue, displayName)))
        {
            return null;
        }

        string? storedDisplayName = ConversionHeuristics.BestNonEmpty(displayName);
        string normalizedDisplayName = NormalizeInteractionDisplayName(storedDisplayName);

        await gate.WaitAsync(cancellationToken);

        try
        {
            var matchingParticipantIdentities = await dbContext.ContactIdentities
                .Where(identity => identity.Type == ContactIdentityType.InteractionParticipant)
                .Where(identity => normalizedParticipantValue == null ? identity.Value == null : identity.Value == normalizedParticipantValue)
                .OrderBy(identity => identity.ContactId == null ? 1 : 0)
                .ThenBy(identity => identity.Id)
                .ToListAsync(cancellationToken);

            var exactInteractionIdentity = matchingParticipantIdentities.FirstOrDefault(
                identity => NormalizeInteractionDisplayName(identity.DisplayName) == normalizedDisplayName);
            if (exactInteractionIdentity is not null)
            {
                return exactInteractionIdentity;
            }

            string? inheritedContactId = null;
            if (normalizedParticipantValue is not null)
            {
                inheritedContactId = (await dbContext.ContactIdentities
                        .Where(identity => identity.Value == normalizedParticipantValue)
                        .Select(identity => identity.ContactId)
                        .Where(contactId => !string.IsNullOrWhiteSpace(contactId))
                        .Distinct()
                        .ToListAsync(cancellationToken))
                    .SingleOrDefault();
            }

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
        string? storedDisplayName = ConversionHeuristics.BestNonEmpty(displayName);
        if (storedDisplayName is null || ConversionHeuristics.LooksLikeWeakSuggestedContactName(storedDisplayName))
        {
            return null;
        }

        string mentionDisplayName = storedDisplayName;
        string normalizedDisplayName = NormalizeInteractionDisplayName(mentionDisplayName);
        await gate.WaitAsync(cancellationToken);

        try
        {
            var matchingIdentities = await dbContext.ContactIdentities
                .Where(identity => identity.Type == ContactIdentityType.InteractionMention)
                .Where(identity => identity.Participations.Any(participation => participation.InteractionId == interactionId))
                .OrderBy(identity => identity.Id)
                .ToListAsync(cancellationToken);
            var existingIdentity = matchingIdentities.FirstOrDefault(
                identity => NormalizeInteractionDisplayName(identity.DisplayName) == normalizedDisplayName);
            if (existingIdentity is not null)
            {
                return existingIdentity;
            }

            var identity = new ContactIdentityEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                ContactId = null,
                DisplayName = mentionDisplayName,
                Type = ContactIdentityType.InteractionMention,
                Value = null,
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
        string normalized = ConversionHeuristics.NormalizeWhitespace(displayName);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        return ConversionHeuristics.LooksLikeHumanDisplayName(normalized)
            ? ConversionHeuristics.NormalizeName(normalized)
            : normalized.ToLowerInvariant();
    }

    /// <summary>
    /// Normalizes the stable interaction-participant value so emails and URLs can be matched consistently.
    /// </summary>
    private static string? NormalizeInteractionParticipantValue(string? participantValue)
    {
        string normalized = ConversionHeuristics.NormalizeWhitespace(participantValue);
        if (normalized.Length == 0)
        {
            return null;
        }

        return ConversionHeuristics.LooksLikeEmailAddress(normalized) || ConversionHeuristics.LooksLikeUrl(normalized)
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
        string? normalizedEvidence = ConversionHeuristics.BestNonEmpty(evidence);
        return normalizedEvidence is null
            ? $"Created interaction mention identity for '{displayName}'."
            : $"Created interaction mention identity for '{displayName}' from evidence '{normalizedEvidence}'.";
    }
}
