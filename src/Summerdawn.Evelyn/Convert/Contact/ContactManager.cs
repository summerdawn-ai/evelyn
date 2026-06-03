using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Owns the cached contact indexes and performs write-through contact creation and identity enrichment.
/// </summary>
public sealed class ContactManager(IEvelynDerivedRepository repository, ContactComparer comparer) : IContactManager, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private Dictionary<string, ContactRecordWithIdentities> contactsById = new(StringComparer.Ordinal);
    private ContactLookupIndex? lookupIndex;
    private bool isLoaded;

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureLoadedAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        return lookupIndex ?? ContactLookupIndex.Create(Array.Empty<ContactRecordWithIdentities>());
    }

    /// <inheritdoc />
    public async Task<ContactResolutionResult?> ResolveOrCreateAsync(
        string? emailAddress,
        string? displayName,
        string? linkedInProfileUrl = null,
        bool allowCreate = true,
        CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);

        try
        {
            var match = comparer.Match(
                lookupIndex ?? ContactLookupIndex.Create(Array.Empty<ContactRecordWithIdentities>()),
                emailAddress,
                displayName,
                linkedInProfileUrl);

            if (match is not null)
            {
                var contact = contactsById[match.ContactId];
                if (match.SuggestedIdentity is not null)
                {
                    var identity = ContactIdentityRecord.Create(
                        contact.Id,
                        match.SuggestedIdentity.Kind,
                        match.SuggestedIdentity.Value,
                        match.SuggestedIdentity.SourceKind,
                        match.SuggestedIdentity.IsPrimary,
                        match.SuggestedIdentity.Confidence,
                        match.SuggestedIdentity.Evidence,
                        DateTimeOffset.UtcNow);

                    await repository.AddContactIdentityAsync(identity, cancellationToken);
                    contact = ContactRecordWithIdentities.Create(contact, contact.Identities.Concat([identity]).ToArray());
                    contactsById[contact.Id] = contact;
                    lookupIndex = ContactLookupIndex.Create(contactsById.Values);
                }

                return new ContactResolutionResult(contact, match.Confidence, match.Evidence, false);
            }

            if (ConvertHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl) ||
                (!string.IsNullOrWhiteSpace(emailAddress) && ConvertHeuristics.LooksAutomated(emailAddress, displayName)))
            {
                return null;
            }

            if (!allowCreate)
            {
                return null;
            }

            string? createdDisplayName = ConvertHeuristics.BestNonEmpty(displayName, emailAddress, linkedInProfileUrl);
            if (createdDisplayName is null)
            {
                return null;
            }

            var now = DateTimeOffset.UtcNow;
            (string? givenName, string? familyName) = ConvertHeuristics.SplitDisplayName(displayName);
            var contactRecord = ContactRecord.Create(
                DerivedProcessingStates.Provisional,
                "Derived",
                createdDisplayName,
                givenName,
                familyName,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                now);

            var identities = new List<ContactIdentityRecord>();
            if (!string.IsNullOrWhiteSpace(emailAddress))
            {
                identities.Add(
                    ContactIdentityRecord.Create(
                        contactRecord.Id,
                        "EmailAddress",
                        ConvertHeuristics.NormalizeWhitespace(emailAddress),
                        "Derived",
                        true,
                        0.85,
                        $"Seeded email identity from unmatched source participant '{createdDisplayName}'.",
                        now));
            }

            if (!string.IsNullOrWhiteSpace(linkedInProfileUrl))
            {
                identities.Add(
                    ContactIdentityRecord.Create(
                        contactRecord.Id,
                        "LinkedInProfileUrl",
                        ConvertHeuristics.NormalizeWhitespace(linkedInProfileUrl),
                        "Derived",
                        true,
                        0.9,
                        $"Seeded LinkedIn identity from unmatched source participant '{createdDisplayName}'.",
                        now));
            }

            await repository.AddContactGraphAsync(contactRecord, identities, cancellationToken);

            var createdContact = ContactRecordWithIdentities.Create(contactRecord, identities);
            contactsById[createdContact.Id] = createdContact;
            lookupIndex = ContactLookupIndex.Create(contactsById.Values);

            return new ContactResolutionResult(
                createdContact,
                0.55,
                $"Created provisional contact from unmatched source participant '{createdDisplayName}'.",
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

            var contacts = await repository.LoadContactsAsync(cancellationToken);
            var identities = await repository.LoadContactIdentitiesAsync(cancellationToken);
            var identitiesByContactId = identities
                .GroupBy(identity => identity.ContactId)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<ContactIdentityRecord>)group.ToArray(), StringComparer.Ordinal);

            contactsById = contacts.ToDictionary(
                contact => contact.Id,
                contact => ContactRecordWithIdentities.Create(
                    contact,
                    identitiesByContactId.GetValueOrDefault(contact.Id, Array.Empty<ContactIdentityRecord>())),
                StringComparer.Ordinal);

            lookupIndex = ContactLookupIndex.Create(contactsById.Values);
            isLoaded = true;
        }
        finally
        {
            gate.Release();
        }
    }
}
