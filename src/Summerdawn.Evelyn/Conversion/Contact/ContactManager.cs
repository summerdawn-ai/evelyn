using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Maintains the in-memory contact lookup indexes and serializes contact resolution, identity enrichment, and provisional contact creation.
/// </summary>
public sealed class ContactManager(EvelynDerivedDbContext dbContext, ContactComparer comparer) : IContactManager, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private Dictionary<string, ContactEntity> contactsById = new(StringComparer.Ordinal);
    private ContactLookupIndex? lookupIndex;
    private bool isLoaded;

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureLoadedAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        return lookupIndex ?? ContactLookupIndex.Create(Array.Empty<ContactEntity>());
    }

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

        await EnsureLoadedAsync(cancellationToken);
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
                NeedsDeduplication = inheritedContactId is null,
                SourceConfidence = inheritedContactId is null ? 0.85 : 0.98,
                SourceEvidence = evidence,
            };

            await dbContext.ContactIdentities.AddAsync(identity, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            if (identity.ContactId is not null && contactsById.TryGetValue(identity.ContactId, out var contact))
            {
                contact.Identities = contact.Identities.Concat([identity]).ToList();
                contactsById[contact.Id] = contact;
                lookupIndex = ContactLookupIndex.Create(contactsById.Values);
            }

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

        string normalizedDisplayName = NormalizeInteractionDisplayName(storedDisplayName);
        await EnsureLoadedAsync(cancellationToken);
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
                DisplayName = storedDisplayName,
                Type = ContactIdentityType.InteractionMention,
                Value = null,
                SourceMethod = sourceMethod,
                SourceKind = sourceKind,
                NeedsDeduplication = true,
                SourceConfidence = 0.6,
                SourceEvidence = BuildInteractionMentionEvidence(storedDisplayName, evidence),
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
    [Obsolete("Use GetOrCreateInteractionParticipantIdentityAsync for conversion-stage interaction participants. This method is transitional and will be removed.")]
    public async Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);

        try
        {
            // Prefer an existing match, but enrich that contact with a newly discovered identity when the comparer found one.
            var match = comparer.Match(lookupIndex ?? ContactLookupIndex.Create(Array.Empty<ContactEntity>()), emailAddress, displayName, linkedInProfileUrl, sourceKind,
                sourceMethod);

            if (match is not null)
            {
                var contact = contactsById[match.ContactId];
                if (match.SuggestedIdentity is not null)
                {
                    var identity = new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("D"),
                        ContactId = contact.Id,
                        Type = match.SuggestedIdentity.Type,
                        Value = match.SuggestedIdentity.Value,
                        SourceMethod = match.SuggestedIdentity.SourceMethod,
                        SourceKind = match.SuggestedIdentity.SourceKind,
                        SourceConfidence = match.SuggestedIdentity.SourceConfidence,
                        SourceEvidence = match.SuggestedIdentity.SourceEvidence,
                    };

                    await dbContext.ContactIdentities.AddAsync(identity, cancellationToken);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    contact.Identities = contact.Identities.Concat([identity]).ToList();
                    contactsById[contact.Id] = contact;
                    lookupIndex = ContactLookupIndex.Create(contactsById.Values);
                }

                return new ContactResolutionResult(contact, match.Confidence, match.Evidence, false);
            }

            // Stop here for self/automated addresses because they should never become real contacts in the graph.
            if (ConversionHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl) ||
                (!string.IsNullOrWhiteSpace(emailAddress) && ConversionHeuristics.LooksAutomated(emailAddress, displayName)
                ))
            {
                return null;
            }

            if (!allowCreate)
            {
                return null;
            }

            // Stage-three provisional contacts keep only the raw human display name. Email-only or URL-only
            // participants still become contacts, but their display name stays empty until dedup can resolve them.
            string? sourceLabel = ConversionHeuristics.BestNonEmpty(displayName, emailAddress, linkedInProfileUrl);
            if (sourceLabel is null)
            {
                return null;
            }

            string createdDisplayName = ConversionHeuristics.NormalizeDedupDisplayName(displayName);
            (string? givenName, string? familyName) = ConversionHeuristics.SplitDisplayName(displayName);
            var createdContact = new ContactEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                DisplayName = createdDisplayName,
                GivenName = givenName,
                FamilyName = familyName,
                PrimaryCompany = null,
                PrimaryTitle = null,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                NeedsEnrichment = false,
                NeedsRollup = false,
                SourceMethod = sourceMethod,
                SourceKind = sourceKind,
                SourceConfidence = null,
                SourceEvidence = null,
                Notes = [],
                Identities = [],
            };

            var identities = new List<ContactIdentityEntity>();
            if (!string.IsNullOrWhiteSpace(emailAddress))
            {
                identities.Add(
                    new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("D"),
                        ContactId = createdContact.Id,
                        Type = ContactIdentityType.EmailAddress,
                        Value = ConversionHeuristics.NormalizeWhitespace(emailAddress).ToLowerInvariant(),
                        SourceMethod = sourceMethod,
                        SourceKind = sourceKind,
                        SourceConfidence = 0.85,
                        SourceEvidence = $"Seeded email identity from unmatched source participant '{sourceLabel}'.",
                    });
            }

            if (!string.IsNullOrWhiteSpace(linkedInProfileUrl))
            {
                identities.Add(
                    new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("D"),
                        ContactId = createdContact.Id,
                        Type = ContactIdentityType.LinkedInProfileUrl,
                        Value = ConversionHeuristics.NormalizeWhitespace(linkedInProfileUrl),
                        SourceMethod = sourceMethod,
                        SourceKind = sourceKind,
                        SourceConfidence = 0.9,
                        SourceEvidence = $"Seeded LinkedIn identity from unmatched source participant '{sourceLabel}'.",
                    });
            }

            createdContact.SourceConfidence = identities.Count > 0 ? identities.Max(identity => identity.SourceConfidence) : 0.55;
            createdContact.SourceEvidence = sourceMethod == DataSourceMethod.Llm
                ? $"Created contact candidate from interaction-enrichment suggestion '{sourceLabel}'."
                : $"Created contact candidate from unmatched source participant '{sourceLabel}'.";
            createdContact.Identities = identities;
            await dbContext.Contacts.AddAsync(createdContact, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            // Refresh the in-memory caches immediately so later resolutions in the same run can see the new contact.
            contactsById[createdContact.Id] = createdContact;
            lookupIndex = ContactLookupIndex.Create(contactsById.Values);

            return new ContactResolutionResult(
                createdContact,
                0.55,
                $"Created contact candidate from unmatched source participant '{sourceLabel}'.",
                true);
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
    /// Lazily loads contacts and identities from the derived store into the in-memory lookup cache.
    /// </summary>
    private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (isLoaded)
        {
            return;
        }

        await gate.WaitAsync(cancellationToken);

        try
        {
            if (isLoaded)
            {
                return;
            }

            // Load and normalize the current contact graph once so all later resolutions can stay in-memory.
            var contacts = await dbContext.Contacts
                .AsNoTracking()
                .Include(contact => contact.Identities)
                .OrderBy(contact => contact.Id)
                .ToListAsync(cancellationToken);

            foreach (var contact in contacts)
            {
                contact.Identities = contact.Identities
                    .OrderBy(identity => identity.Type)
                    .ThenBy(identity => identity.Value)
                    .ThenBy(identity => identity.Id)
                    .ToList();
            }

            contactsById = contacts.ToDictionary(contact => contact.Id, contact => contact, StringComparer.Ordinal);

            lookupIndex = ContactLookupIndex.Create(contactsById.Values);
            isLoaded = true;
        }
        finally
        {
            gate.Release();
        }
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
