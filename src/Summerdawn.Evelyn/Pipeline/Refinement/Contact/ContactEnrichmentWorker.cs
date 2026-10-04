using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Enriches one contact inside its own scoped service graph.
/// </summary>
public sealed class ContactEnrichmentWorker(EvelynDerivedDbContext dbContext, IEvelynRawRepository rawRepository, ILinkedInProfileClient linkedInProfileClient, IContactEnrichmentProcessor contactEnrichmentProcessor,
    ILogger<ContactEnrichmentWorker> logger)
{
    private const string AttributeSourceEvidence = "Inferred by contact enrichment from source-backed contact profile data.";

    /// <summary>
    /// Loads, enriches, and saves one contact work item.
    /// </summary>
    public async Task<ContactWorkResult> RunAsync(string contactId, CancellationToken cancellationToken = default)
    {
        // Load the tracked contact with identities, attributes, and notes because enrichment reads the current state and mutates only the ContactEnrichment-owned rows.
        var contact = await dbContext.Contacts
            .Include(candidate => candidate.Identities)
            .Include(candidate => candidate.Attributes)
            .Include(candidate => candidate.Notes)
            .SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken);
        if (contact is null)
        {
            logger.LogWarning("Contact {ContactId} was not found for enrichment.", contactId);
            return new ContactWorkResult(ContactWorkStatus.Error, null);
        }

        try
        {
            // Gather all raw/profile material first so we can cheaply skip contacts with no meaningful source input.
            var context = await BuildContactContextAsync(contact, rawRepository, cancellationToken);
            if (!HasContactSourceMaterial(context))
            {
                contact.NeedsEnrichment = false;
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Ignored contact {Contact} because no source material was available.", contact.ToDisplayString());
                return new ContactWorkResult(ContactWorkStatus.Skipped, contact.SourceKind);
            }

            // Persist the desired state and clear only the source-backed enrichment flag so rollup stays independently scheduled.
            var result = await contactEnrichmentProcessor.EnrichAsync(context, cancellationToken);
            await SaveContactEnrichmentAsync(contact, result, cancellationToken);
            logger.LogInformation("Enriched contact {Contact}.", contact.ToDisplayString());
            return new ContactWorkResult(ContactWorkStatus.Enriched, contact.SourceKind);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Propagate requested shutdown instead of logging it as an enrichment failure.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to enrich contact {Contact}", contact.ToDisplayString());
            return new ContactWorkResult(ContactWorkStatus.Error, contact.SourceKind);
        }
    }

    /// <summary>
    /// Loads the raw and public-profile sources that feed one contact-enrichment prompt.
    /// </summary>
    private async Task<ContactEnrichmentContext> BuildContactContextAsync(ContactEntity contact, IEvelynRawRepository rawRepository, CancellationToken cancellationToken)
    {
        // Resolve the raw-source keys from derived identities before fetching any external context.
        string? microsoftContactId = GetIdentityValue(contact, ContactIdentityType.MicrosoftContactId);
        string? linkedInProfileUrl = GetIdentityValue(contact, ContactIdentityType.LinkedInProfileUrl);

        var rawMicrosoftContact = microsoftContactId is null ? null : await rawRepository.LoadContactAsync(microsoftContactId, cancellationToken);
        var rawLinkedInConnection = linkedInProfileUrl is null ? null : await rawRepository.LoadLinkedInConnectionAsync(linkedInProfileUrl, cancellationToken);
        var linkedInPublicProfile = linkedInProfileUrl is null ? null : (await linkedInProfileClient.GetProfileAsync(linkedInProfileUrl, cancellationToken))?.Profile;

        // Keep all source material in one prompt context so the processor does not need to perform more I/O.
        return new ContactEnrichmentContext(contact, rawMicrosoftContact, rawLinkedInConnection, linkedInPublicProfile);
    }

    /// <summary>
    /// Determines whether the contact has enough raw or public source material to justify an LLM pass.
    /// </summary>
    private static bool HasContactSourceMaterial(ContactEnrichmentContext context) =>
        context.RawMicrosoftContact is not null ||
        context.RawLinkedInConnection is not null ||
        context.LinkedInProfile is not null;

    /// <summary>
    /// Reads one identity value from a contact aggregate.
    /// </summary>
    private static string? GetIdentityValue(ContactEntity contact, ContactIdentityType kind) =>
        contact.Identities
            .Where(identity => identity.Type == kind)
            .OrderBy(identity => identity.CreatedUtc)
            .Select(identity => identity.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>
    /// Saves one contact's desired enrichment state and updates only the ContactEnrichment-owned rows that actually changed.
    /// </summary>
    private async Task SaveContactEnrichmentAsync(ContactEntity contact, ContactEnrichmentResult result, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        ApplyContactDetails(contact, result.Contact);
        contact.Summary = NormalizeNull(result.Summary);
        contact.NeedsEnrichment = false;

        SyncAttributes(contact, result.Attributes);
        SyncNotes(contact, result.Notes);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Applies the desired canonical contact fields from the agent output.
    /// </summary>
    private static void ApplyContactDetails(ContactEntity contact, ContactEnrichmentContactDetails desired)
    {
        string? displayName = NormalizeNull(desired.DisplayName);
        if (displayName is not null)
        {
            contact.DisplayName = displayName;
        }

        contact.GivenName = NormalizeNull(desired.GivenName);
        contact.FamilyName = NormalizeNull(desired.FamilyName);
        contact.PrimaryCompany = NormalizeNull(desired.PrimaryCompany);
        contact.PrimaryTitle = NormalizeNull(desired.PrimaryTitle);
    }

    /// <summary>
    /// Synchronizes the ContactEnrichment-owned attribute rows to the desired state without recreating unchanged rows.
    /// </summary>
    private void SyncAttributes(ContactEntity contact, IReadOnlyList<ContactEnrichmentAttribute> desiredAttributes)
    {
        var existingByKey = contact.Attributes
            .Where(attribute => attribute.SourceKind == DataSourceKind.ContactEnrichment)
            .GroupBy(BuildAttributeKey)
            .ToDictionary(group => group.Key, group => group.OrderBy(attribute => attribute.CreatedUtc).ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var desired in desiredAttributes)
        {
            string key = BuildAttributeKey(desired);
            if (existingByKey.TryGetValue(key, out var existing))
            {
                UpdateAttribute(existing[0], desired);
                foreach (var duplicate in existing.Skip(1))
                {
                    dbContext.ContactAttributes.Remove(duplicate);
                }

                existingByKey.Remove(key);
                continue;
            }

            dbContext.ContactAttributes.Add(new ContactAttributeEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                ContactId = contact.Id,
                Type = desired.Type,
                Value = desired.Value,
                Relation = desired.Relation,
                Stability = desired.Stability,
                SourceKind = DataSourceKind.ContactEnrichment,
                SourceMethod = DataSourceMethod.Llm,
                SourceConfidence = 0.9,
                SourceEvidence = AttributeSourceEvidence,
            });
        }

        foreach (var stale in existingByKey.SelectMany(group => group.Value))
        {
            dbContext.ContactAttributes.Remove(stale);
        }
    }

    /// <summary>
    /// Synchronizes the ContactEnrichment-owned note rows to the desired state without recreating unchanged rows.
    /// </summary>
    private void SyncNotes(ContactEntity contact, IReadOnlyList<ContactEnrichmentNote> desiredNotes)
    {
        var existingByKey = contact.Notes
            .Where(note => note.SourceKind == DataSourceKind.ContactEnrichment)
            .GroupBy(BuildNoteKey)
            .ToDictionary(group => group.Key, group => group.OrderBy(note => note.CreatedUtc).ToList(), StringComparer.OrdinalIgnoreCase);

        foreach (var desired in desiredNotes)
        {
            string key = BuildNoteKey(desired);
            if (existingByKey.TryGetValue(key, out var existing))
            {
                UpdateNote(existing[0], desired);
                foreach (var duplicate in existing.Skip(1))
                {
                    dbContext.ContactNotes.Remove(duplicate);
                }

                existingByKey.Remove(key);
                continue;
            }

            dbContext.ContactNotes.Add(new ContactNoteEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                ContactId = contact.Id,
                Type = desired.Type,
                Text = desired.Text,
                SourceKind = DataSourceKind.ContactEnrichment,
                SourceMethod = DataSourceMethod.Llm,
                SourceConfidence = 0.9,
            });
        }

        foreach (var stale in existingByKey.SelectMany(group => group.Value))
        {
            dbContext.ContactNotes.Remove(stale);
        }
    }

    /// <summary>
    /// Updates one existing attribute row in place when its metadata changed.
    /// </summary>
    private static void UpdateAttribute(ContactAttributeEntity existing, ContactEnrichmentAttribute desired)
    {
        existing.Type = desired.Type;
        existing.Value = desired.Value;
        existing.Relation = desired.Relation;
        existing.Stability = desired.Stability;
        existing.SourceKind = DataSourceKind.ContactEnrichment;
        existing.SourceMethod = DataSourceMethod.Llm;
        existing.SourceEvidence = AttributeSourceEvidence;
        existing.SourceConfidence = 0.9;
    }

    /// <summary>
    /// Updates one existing note row in place when its metadata changed.
    /// </summary>
    private static void UpdateNote(ContactNoteEntity existing, ContactEnrichmentNote desired)
    {
        existing.Type = desired.Type;
        existing.Text = desired.Text;
        existing.SourceKind = DataSourceKind.ContactEnrichment;
        existing.SourceMethod = DataSourceMethod.Llm;
        existing.SourceEvidence = null;
        existing.SourceConfidence = 0.9;
    }

    /// <summary>
    /// Builds a normalized comparison key for one contact attribute.
    /// </summary>
    private static string BuildAttributeKey(ContactAttributeEntity attribute) => BuildAttributeKey(attribute.Type, attribute.Relation, attribute.Value);

    /// <summary>
    /// Builds a normalized comparison key for one desired contact attribute.
    /// </summary>
    private static string BuildAttributeKey(ContactEnrichmentAttribute attribute) => BuildAttributeKey(attribute.Type, attribute.Relation, attribute.Value);

    /// <summary>
    /// Builds a normalized comparison key for one contact note.
    /// </summary>
    private static string BuildNoteKey(ContactNoteEntity note) => BuildNoteKey(note.Type, note.Text);

    /// <summary>
    /// Builds a normalized comparison key for one desired contact note.
    /// </summary>
    private static string BuildNoteKey(ContactEnrichmentNote note) => BuildNoteKey(note.Type, note.Text);

    /// <summary>
    /// Builds a normalized comparison key for one attribute payload.
    /// </summary>
    private static string BuildAttributeKey(AttributeType type, string? relation, string value) =>
        $"{type}|{NormalizeComparisonValue(relation)}|{NormalizeComparisonValue(value)}";

    /// <summary>
    /// Builds a normalized comparison key for one note payload.
    /// </summary>
    private static string BuildNoteKey(NoteType type, string text) =>
        $"{type}|{NormalizeComparisonValue(text)}";

    /// <summary>
    /// Normalizes nullable text for stable comparisons.
    /// </summary>
    private static string NormalizeComparisonValue(string? value) =>
        (NormalizeWhitespace(value) ?? string.Empty).ToLowerInvariant();

    /// <summary>
    /// Trims a text value and converts blank strings into <see langword="null"/>.
    /// </summary>
    private static string? NormalizeNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Represents the worker outcome for one contact.
    /// </summary>
    public sealed record ContactWorkResult(ContactWorkStatus Status, DataSourceKind? SourceKind);

    /// <summary>
    /// Specifies the worker outcome for one contact.
    /// </summary>
    public enum ContactWorkStatus
    {
        /// <summary>
        /// Indicates that the contact was enriched successfully.
        /// </summary>
        Enriched,

        /// <summary>
        /// Indicates that the contact was reviewed but skipped.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the contact work item failed.
        /// </summary>
        Error,
    }
}
