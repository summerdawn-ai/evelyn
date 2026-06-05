using System.Globalization;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Owns the cached contact indexes and performs write-through contact creation and identity enrichment.
/// </summary>
public sealed class ContactManager(
    EvelynDerivedDbContext dbContext, ContactComparer comparer) : IContactManager, IAsyncDisposable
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
    public async Task<ContactResolutionResult?> ResolveOrCreateAsync(
        string? emailAddress, string? displayName, string? linkedInProfileUrl = null, bool allowCreate = true,
        CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);

        try
        {
            var match = comparer.Match(
                lookupIndex ?? ContactLookupIndex.Create(Array.Empty<ContactEntity>()),
                emailAddress,
                displayName,
                linkedInProfileUrl);

            if (match is not null)
            {
                var contact = contactsById[match.ContactId];
                if (match.SuggestedIdentity is not null)
                {
                    var identity = new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ContactId = contact.Id,
                        Kind = match.SuggestedIdentity.Kind,
                        Value = match.SuggestedIdentity.Value,
                        SourceKind = match.SuggestedIdentity.SourceKind,
                        IsPrimary = match.SuggestedIdentity.IsPrimary,
                        Confidence = match.SuggestedIdentity.Confidence,
                        Evidence = match.SuggestedIdentity.Evidence,
                        CreatedUtc = FormatUtc(DateTimeOffset.UtcNow),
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

            if (ConvertHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl) ||
                (
                    !string.IsNullOrWhiteSpace(
                        emailAddress) && ConvertHeuristics.LooksAutomated(emailAddress, displayName)
                ))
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
            string persistedUtc = FormatUtc(now);
            var createdContact = new ContactEntity
            {
                Id = Guid.NewGuid().ToString("N"),
                ProcessingState = DerivedProcessingStates.Provisional,
                SourceKind = "Derived",
                DisplayName = createdDisplayName,
                GivenName = givenName,
                FamilyName = familyName,
                PrimaryCompany = null,
                PrimaryTitle = null,
                Category = null,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                Notes = null,
                CreatedUtc = persistedUtc,
                LastUpdatedUtc = persistedUtc,
                Identities = [],
            };

            var identities = new List<ContactIdentityEntity>();
            if (!string.IsNullOrWhiteSpace(emailAddress))
            {
                identities.Add(
                    new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ContactId = createdContact.Id,
                        Kind = "EmailAddress",
                        Value = ConvertHeuristics.NormalizeWhitespace(emailAddress),
                        SourceKind = "Derived",
                        IsPrimary = true,
                        Confidence = 0.85,
                        Evidence = $"Seeded email identity from unmatched source participant '{createdDisplayName}'.",
                        CreatedUtc = persistedUtc,
                    });
            }

            if (!string.IsNullOrWhiteSpace(linkedInProfileUrl))
            {
                identities.Add(
                    new ContactIdentityEntity
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ContactId = createdContact.Id,
                        Kind = "LinkedInProfileUrl",
                        Value = ConvertHeuristics.NormalizeWhitespace(linkedInProfileUrl),
                        SourceKind = "Derived",
                        IsPrimary = true,
                        Confidence = 0.9,
                        Evidence =
                            $"Seeded LinkedIn identity from unmatched source participant '{createdDisplayName}'.",
                        CreatedUtc = persistedUtc,
                    });
            }

            createdContact.Identities = identities;
            await dbContext.Contacts.AddAsync(createdContact, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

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

            var contacts = await dbContext.Contacts
                .AsNoTracking()
                .Include(contact => contact.Identities)
                .OrderBy(contact => contact.Id)
                .ToListAsync(cancellationToken);

            foreach (var contact in contacts)
            {
                contact.Identities = contact.Identities
                    .OrderBy(identity => identity.Kind)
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

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
