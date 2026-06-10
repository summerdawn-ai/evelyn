using System.Globalization;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Enriches one contact inside its own scoped service graph.
/// </summary>
public sealed class ContactEnrichmentWorker(EvelynDerivedDbContext dbContext, IEvelynRawRepository rawRepository, ILinkedInProfileClient linkedInProfileClient, ContactEnricher contactEnricher, ILogger<ContactEnrichmentWorker> logger)
{
    /// <summary>
    /// Loads, enriches, and saves one contact work item.
    /// </summary>
    public async Task<ContactWorkResult> RunAsync(string contactId, CancellationToken cancellationToken = default)
    {
        // Load the tracked contact with identities because enrichment may update summary and generated attributes.
        var contact = await dbContext.Contacts
            .Include(candidate => candidate.Identities)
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
                contact.ProcessingState = DerivedProcessingStates.Enriched;
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Skipped contact {Contact} because no source material was available.", contact.ToDisplayString());
                return new ContactWorkResult(ContactWorkStatus.Skipped, contact.SourceKind);
            }

            // Treat an empty agent result as a reviewed no-op rather than a hard failure.
            var result = await contactEnricher.EnrichAsync(context, cancellationToken);
            if (result.Summary is null && result.Topics.Count == 0)
            {
                contact.ProcessingState = DerivedProcessingStates.Enriched;
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Skipped contact {Contact} because enrichment returned no summary or topics.", contact.ToDisplayString());
                return new ContactWorkResult(ContactWorkStatus.Skipped, contact.SourceKind);
            }

            // Persist the summary/topics and workflow marker together so reruns stay idempotent.
            await SaveContactEnrichmentAsync(contact, result.Summary, result.Topics, DateTimeOffset.UtcNow, cancellationToken);
            logger.LogInformation("Enriched contact {Contact}.", contact.ToDisplayString());
            return new ContactWorkResult(ContactWorkStatus.Enriched, contact.SourceKind);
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
        string? outlookContactId = GetIdentityValue(contact, "OutlookContactId");
        string? linkedInProfileUrl = GetIdentityValue(contact, "LinkedInProfileUrl");

        var rawOutlookContact = outlookContactId is null
            ? null
            : await rawRepository.LoadContactAsync(outlookContactId, cancellationToken);
        var rawLinkedInConnection = linkedInProfileUrl is null
            ? null
            : await rawRepository.LoadLinkedInConnectionAsync(linkedInProfileUrl, cancellationToken);
        var linkedInPublicProfile = linkedInProfileUrl is null
            ? null
            : (await linkedInProfileClient.GetProfileAsync(linkedInProfileUrl, cancellationToken))?.Profile;

        // Keep all source material in one prompt context so the enricher does not need to perform more I/O.
        return new ContactEnrichmentContext(contact, rawOutlookContact, rawLinkedInConnection, linkedInPublicProfile);
    }

    /// <summary>
    /// Determines whether the contact has enough raw or public source material to justify an LLM pass.
    /// </summary>
    private static bool HasContactSourceMaterial(ContactEnrichmentContext context) =>
        !string.IsNullOrWhiteSpace(context.RawOutlookContact?.PersonalNotes) ||
        context.RawLinkedInConnection is not null ||
        context.LinkedInProfile is not null;

    /// <summary>
    /// Reads one identity value from a contact aggregate.
    /// </summary>
    private static string? GetIdentityValue(ContactEntity contact, string kind) =>
        contact.Identities
            .Where(identity => string.Equals(identity.Kind, kind, StringComparison.Ordinal))
            .OrderByDescending(identity => identity.IsPrimary)
            .ThenBy(identity => identity.CreatedUtc)
            .Select(identity => identity.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>
    /// Saves one contact's enrichment output and replaces the topic/progress attributes as a unit.
    /// </summary>
    private async Task SaveContactEnrichmentAsync(ContactEntity contact, string? summary, IReadOnlyList<string> topics, DateTimeOffset timestampUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        contact.ProcessingState = DerivedProcessingStates.Enriched;
        contact.Summary = summary;

        // Replace generated attributes in one transaction so retries never accumulate stale topics.
        await dbContext.ContactAttributes
            .Where(attribute => attribute.ContactId == contact.Id && (attribute.Type == "Topic" || attribute.Type == "LlmEnriched"))
            .ExecuteDeleteAsync(cancellationToken);

        foreach (string topic in topics
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Select(topic => topic.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await dbContext.ContactAttributes.AddAsync(
                new ContactAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    ContactId = contact.Id,
                    Type = "Topic",
                    Value = topic,
                    SourceMethod = "Llm",
                    Confidence = 0.9,
                    Evidence = null,
                },
                cancellationToken);
        }

        await dbContext.ContactAttributes.AddAsync(
            new ContactAttributeEntity
            {
                Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                ContactId = contact.Id,
                Type = "LlmEnriched",
                Value = FormatUtc(timestampUtc),
                SourceMethod = "Llm",
                Confidence = 1.0,
                Evidence = null,
            },
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>
    /// Represents the worker outcome for one contact.
    /// </summary>
    public sealed record ContactWorkResult(ContactWorkStatus Status, string? SourceKind);

    /// <summary>
    /// Specifies the worker outcome for one contact.
    /// </summary>
    public enum ContactWorkStatus
    {
        Enriched,
        Skipped,
        Error,
    }
}
