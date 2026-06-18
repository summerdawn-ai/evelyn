using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Serializes contact resolution, identity enrichment, and provisional contact creation against the derived database.
/// </summary>
public sealed class ContactManager(EvelynDerivedDbContext dbContext, ContactComparer comparer) : IContactManager, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);

        try
        {
            var match = await comparer.MatchAsync(dbContext, emailAddress, displayName, linkedInProfileUrl, sourceKind, sourceMethod, cancellationToken);

            if (match is not null)
            {
                var contact = await LoadContactAsync(match.ContactId, cancellationToken);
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
                        IsPrimary = match.SuggestedIdentity.IsPrimary,
                        SourceConfidence = match.SuggestedIdentity.SourceConfidence,
                        SourceEvidence = match.SuggestedIdentity.SourceEvidence,
                    };

                    await dbContext.ContactIdentities.AddAsync(identity, cancellationToken);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbContext.Contacts
                        .Where(candidate => candidate.Id == contact.Id)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.NeedsDeduplication, true), cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    contact.NeedsDeduplication = true;
                    contact.Identities = contact.Identities
                        .Concat([identity])
                        .OrderBy(item => item.Type)
                        .ThenBy(item => item.Value)
                        .ThenBy(item => item.Id)
                        .ToList();
                }

                return new ContactResolutionResult(contact, match.Confidence, match.Evidence, false);
            }

            if (ConversionHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl) ||
                (!string.IsNullOrWhiteSpace(emailAddress) && ConversionHeuristics.LooksAutomated(emailAddress, displayName)))
            {
                return null;
            }

            if (!allowCreate)
            {
                return null;
            }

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
                NeedsDeduplication = true,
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
                        Value = ConversionHeuristics.NormalizeWhitespace(emailAddress),
                        SourceMethod = sourceMethod,
                        SourceKind = sourceKind,
                        IsPrimary = true,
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
                        IsPrimary = true,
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

            return new ContactResolutionResult(createdContact, 0.55, $"Created contact candidate from unmatched source participant '{sourceLabel}'.", true);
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

    private async Task<ContactEntity> LoadContactAsync(string contactId, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts
            .AsNoTracking()
            .Include(candidate => candidate.Identities)
            .SingleAsync(candidate => candidate.Id == contactId, cancellationToken);

        contact.Identities = contact.Identities
            .OrderBy(identity => identity.Type)
            .ThenBy(identity => identity.Value)
            .ThenBy(identity => identity.Id)
            .ToList();

        return contact;
    }
}
