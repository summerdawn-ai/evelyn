using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Infers and persists one likely first calendar-event participation for a contact when deterministic guardrails allow it.
/// </summary>
public sealed class ContactAttributionWorker(EvelynDerivedDbContext dbContext, IContactAttributionProcessor attributionProcessor, ILogger<ContactAttributionWorker> logger)
{
    private const int AttributionWindowDays = 7;
    private const double DefaultAttributionConfidence = 0.75;

    /// <summary>
    /// Loads, evaluates, and optionally persists one inferred participation for the supplied contact.
    /// </summary>
    public async Task<ContactAttributionWorkResult> RunAsync(string contactId, CancellationToken cancellationToken = default)
    {
        var contact = await dbContext.Contacts
            .Include(candidate => candidate.Identities)
            .Include(candidate => candidate.Attributes)
            .SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken);
        if (contact is null)
        {
            logger.LogWarning("Contact {ContactId} was not found for attribution.", contactId);
            return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Error, null);
        }

        try
        {
            var linkedInIdentity = GetLinkedInIdentity(contact);
            if (linkedInIdentity is null)
            {
                logger.LogDebug("Skipped contact attribution for {Contact} because it has no LinkedIn identity with a source-created timestamp.", contact.ToDisplayString());
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            var connectionDayStartUtc = ParseSourceTimestamp(linkedInIdentity.SourceCreatedUtc)
                ?? throw new InvalidOperationException($"Contact '{contact.Id}' has an unparsable LinkedIn source-created timestamp '{linkedInIdentity.SourceCreatedUtc}'.");
            connectionDayStartUtc = new DateTimeOffset(connectionDayStartUtc.UtcDateTime.Date, TimeSpan.Zero);
            var windowStartUtc = connectionDayStartUtc.AddDays(-AttributionWindowDays);
            var windowEndExclusiveUtc = connectionDayStartUtc.AddDays(1);

            // Keep the cheap deterministic exclusions in code so the agent only handles the fuzzy attribution judgment.
            if (HasEarlierIdentity(contact, linkedInIdentity.Id, connectionDayStartUtc))
            {
                logger.LogInformation("Skipped contact attribution for {Contact} because another identity existed before the LinkedIn connection date.", contact.ToDisplayString());
                await RemoveInferredParticipationsAsync(linkedInIdentity.Id, keepInteractionId: null, cancellationToken);
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            var linkedInteractions = await dbContext.Interactions
                .Where(interaction => interaction.Participations.Any(participation => participation.ContactIdentity.ContactId == contactId))
                .ToListAsync(cancellationToken);

            if (HasEarlierInteraction(linkedInteractions, connectionDayStartUtc))
            {
                logger.LogInformation("Skipped contact attribution for {Contact} because an interaction already existed before the LinkedIn connection date.", contact.ToDisplayString());
                await RemoveInferredParticipationsAsync(linkedInIdentity.Id, keepInteractionId: null, cancellationToken);
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            if (HasInteractionInWindow(linkedInteractions, windowStartUtc, windowEndExclusiveUtc))
            {
                logger.LogInformation("Skipped contact attribution for {Contact} because an interaction already exists in the candidate window.", contact.ToDisplayString());
                await RemoveInferredParticipationsAsync(linkedInIdentity.Id, keepInteractionId: null, cancellationToken);
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            var candidateEvents = await dbContext.Interactions
                .Include(interaction => interaction.Attributes)
                .Include(interaction => interaction.Notes)
                .Include(interaction => interaction.Participations)
                .ThenInclude(participation => participation.ContactIdentity)
                .Where(interaction =>
                    interaction.Type == InteractionType.CalendarEvent &&
                    !interaction.NeedsEnrichment &&
                    !interaction.IsConfidential &&
                    !interaction.IsIrrelevant)
                .ToListAsync(cancellationToken);
            // Attribution should only reason over the already-visible graph. If enrichment filtered an event out, it is not a valid first-meeting candidate.
            var windowEvents = candidateEvents
                .Where(interaction => IsTimestampInWindow(ParseInteractionTimestamp(interaction), windowStartUtc, windowEndExclusiveUtc))
                .OrderBy(interaction => ParseInteractionTimestamp(interaction))
                .ThenBy(interaction => interaction.Id, StringComparer.Ordinal)
                .ToArray();

            if (windowEvents.Length == 0)
            {
                logger.LogInformation("Skipped contact attribution for {Contact} because no visible calendar events exist in the 7-day window.", contact.ToDisplayString());
                await RemoveInferredParticipationsAsync(linkedInIdentity.Id, keepInteractionId: null, cancellationToken);
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            var context = new ContactAttributionContext(
                contact,
                linkedInIdentity,
                connectionDayStartUtc.ToString("O"),
                windowStartUtc.ToString("O"),
                windowEndExclusiveUtc.ToString("O"),
                windowEvents);
            // The agent sees only the bounded candidate set plus optional query access, so it cannot wander the full graph or attach to hidden events.
            var decision = await attributionProcessor.AttributeAsync(context, cancellationToken);
            if (string.IsNullOrWhiteSpace(decision.InteractionId))
            {
                await RemoveInferredParticipationsAsync(linkedInIdentity.Id, keepInteractionId: null, cancellationToken);
                logger.LogInformation("Contact attribution found no plausible first event for {Contact}.", contact.ToDisplayString());
                return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Skipped, contact.SourceKind);
            }

            var targetInteraction = windowEvents.SingleOrDefault(interaction => interaction.Id == decision.InteractionId)
                ?? throw new InvalidOperationException($"Contact attribution returned interaction '{decision.InteractionId}' outside the supplied candidate window for contact '{contact.Id}'.");

            await SaveInferredParticipationAsync(linkedInIdentity, targetInteraction, decision, cancellationToken);
            logger.LogInformation("Attributed contact {Contact} to event {Interaction}.", contact.ToDisplayString(), targetInteraction.ToDisplayString());
            return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Attributed, contact.SourceKind);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to attribute contact {Contact}", contact.ToDisplayString());
            return new ContactAttributionWorkResult(ContactAttributionWorkStatus.Error, contact.SourceKind);
        }
    }

    /// <summary>
    /// Chooses the earliest LinkedIn identity with a usable source-created timestamp.
    /// </summary>
    private static ContactIdentityEntity? GetLinkedInIdentity(ContactEntity contact) =>
        contact.Identities
            .Where(identity => identity.Type == ContactIdentityType.LinkedInProfileUrl && !string.IsNullOrWhiteSpace(identity.SourceCreatedUtc))
            .OrderBy(identity => identity.SourceCreatedUtc, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>
    /// Determines whether the contact has any non-selected identity dated before the LinkedIn connection day.
    /// </summary>
    private static bool HasEarlierIdentity(ContactEntity contact, string linkedInIdentityId, DateTimeOffset connectionDayStartUtc) =>
        contact.Identities
            .Where(identity => identity.Id != linkedInIdentityId)
            .Select(identity => ParseSourceTimestamp(identity.SourceCreatedUtc))
            .Any(parsed => parsed is not null && parsed.Value < connectionDayStartUtc);

    /// <summary>
    /// Determines whether the contact already has an interaction dated before the LinkedIn connection day.
    /// </summary>
    private static bool HasEarlierInteraction(IEnumerable<InteractionEntity> interactions, DateTimeOffset connectionDayStartUtc) =>
        interactions
            .Select(ParseInteractionTimestamp)
            .Any(parsed => parsed is not null && parsed.Value < connectionDayStartUtc);

    /// <summary>
    /// Determines whether the contact already has an interaction in the candidate window.
    /// </summary>
    private static bool HasInteractionInWindow(IEnumerable<InteractionEntity> interactions, DateTimeOffset windowStartUtc, DateTimeOffset windowEndExclusiveUtc) =>
        interactions
            .Select(ParseInteractionTimestamp)
            .Any(parsed => IsTimestampInWindow(parsed, windowStartUtc, windowEndExclusiveUtc));

    /// <summary>
    /// Determines whether the parsed timestamp falls inside the candidate window.
    /// </summary>
    private static bool IsTimestampInWindow(DateTimeOffset? timestamp, DateTimeOffset windowStartUtc, DateTimeOffset windowEndExclusiveUtc) =>
        timestamp is not null &&
        timestamp.Value >= windowStartUtc &&
        timestamp.Value < windowEndExclusiveUtc;

    /// <summary>
    /// Parses a source-created identity timestamp into UTC.
    /// </summary>
    private static DateTimeOffset? ParseSourceTimestamp(string? value)
    {
        string? normalized = ConversionHeuristics.NormalizeDateToUtcMidnight(value);
        return ConversionHeuristics.ParseUtcish(normalized ?? value);
    }

    /// <summary>
    /// Parses the best available interaction timestamp into UTC.
    /// </summary>
    private static DateTimeOffset? ParseInteractionTimestamp(InteractionEntity interaction) =>
        ConversionHeuristics.ParseUtcish(interaction.StartedAtUtc ?? interaction.EndedAtUtc);

    /// <summary>
    /// Removes stale inferred participations for the chosen LinkedIn identity, optionally preserving one target interaction.
    /// </summary>
    private async Task RemoveInferredParticipationsAsync(string contactIdentityId, string? keepInteractionId, CancellationToken cancellationToken)
    {
        var staleParticipations = await dbContext.Participations
            .Where(participation =>
                participation.ContactIdentityId == contactIdentityId &&
                participation.SourceMethod == DataSourceMethod.Llm &&
                (keepInteractionId == null || participation.InteractionId != keepInteractionId))
            .ToListAsync(cancellationToken);
        if (staleParticipations.Count == 0)
        {
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.Participations.RemoveRange(staleParticipations);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Saves the single inferred participation and removes any stale inferred alternatives for the same LinkedIn identity.
    /// </summary>
    private async Task SaveInferredParticipationAsync(ContactIdentityEntity linkedInIdentity, InteractionEntity interaction, ContactAttributionDecision decision,
        CancellationToken cancellationToken)
    {
        var existingParticipations = await dbContext.Participations
            .Where(participation => participation.ContactIdentityId == linkedInIdentity.Id && participation.SourceMethod == DataSourceMethod.Llm)
            .ToListAsync(cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        foreach (var stale in existingParticipations.Where(participation => participation.InteractionId != interaction.Id))
        {
            dbContext.Participations.Remove(stale);
        }

        var inferredParticipation = existingParticipations.SingleOrDefault(participation => participation.InteractionId == interaction.Id);
        if (inferredParticipation is null)
        {
            inferredParticipation = new ParticipationEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                ContactIdentityId = linkedInIdentity.Id,
                InteractionId = interaction.Id,
                SourceMethod = DataSourceMethod.Llm,
                SourceKind = DataSourceKind.LinkedInConnection,
            };
            await dbContext.Participations.AddAsync(inferredParticipation, cancellationToken);
        }

        inferredParticipation.SourceConfidence = NormalizeConfidence(decision.Confidence);
        inferredParticipation.SourceEvidence = BuildAttributionEvidence(linkedInIdentity.SourceCreatedUtc, decision.Evidence);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Normalizes the attribution confidence into the persisted range.
    /// </summary>
    private static double NormalizeConfidence(double? confidence) =>
        confidence is null ? DefaultAttributionConfidence : Math.Clamp(confidence.Value, 0.0, 1.0);

    /// <summary>
    /// Builds a durable evidence string for one inferred participation.
    /// </summary>
    private static string BuildAttributionEvidence(string? linkedInConnectionDateUtc, string? evidence)
    {
        string prefix = string.IsNullOrWhiteSpace(linkedInConnectionDateUtc)
            ? "Inferred from LinkedIn-timed contact attribution"
            : $"Inferred from LinkedIn connection timing ({linkedInConnectionDateUtc.Trim()})";
        return string.IsNullOrWhiteSpace(evidence) ? prefix : $"{prefix}: {evidence.Trim()}";
    }

    /// <summary>
    /// Represents the worker outcome for one contact attribution attempt.
    /// </summary>
    public sealed record ContactAttributionWorkResult(ContactAttributionWorkStatus Status, DataSourceKind? SourceKind);

    /// <summary>
    /// Specifies the worker outcome for one contact attribution attempt.
    /// </summary>
    public enum ContactAttributionWorkStatus
    {
        /// <summary>
        /// Indicates that an inferred participation was saved.
        /// </summary>
        Attributed,

        /// <summary>
        /// Indicates that the contact was reviewed but did not need or justify attribution.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the contact-attribution work item failed.
        /// </summary>
        Error,
    }
}
