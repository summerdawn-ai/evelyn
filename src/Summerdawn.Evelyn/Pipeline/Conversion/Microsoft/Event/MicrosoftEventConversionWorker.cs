using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Conversion;


/// <summary>
/// Loads raw calendar events and upserts their deterministic derived interaction state.
/// </summary>
public sealed class MicrosoftEventConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext,
    MicrosoftEventConversionProcessor calendarEventConversionProcessor, ILogger<MicrosoftEventConversionWorker> logger)
{
    public async Task<(int SourceEventCount, int CreatedInteractionCount, int UpdatedInteractionCount, int SkippedInteractionCount)> RunAsync(
        CancellationToken cancellationToken = default)
    {
        var calendarEvents = await rawRepository.LoadCalendarEventsAsync(cancellationToken);
        logger.LogInformation("Processing {EventCount} raw calendar events.", calendarEvents.Count);

        var existingInteractions = await dbContext.Interactions
            .Where(interaction => interaction.SourceKind == DataSourceKind.CalendarEvent)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var existingBySourceReference = existingInteractions
            .Where(interaction => !string.IsNullOrWhiteSpace(interaction.SourceReference))
            .GroupBy(interaction => interaction.SourceReference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;

        // Calendar-event matching is stable by event id; the change key only decides whether the deterministic event projection should be refreshed.
        foreach (var calendarEvent in calendarEvents)
        {
            string sourceReference = SourceReferenceCodec.CalendarEvent(calendarEvent.EventId);
            existingBySourceReference.TryGetValue(sourceReference, out var existing);
            string? incomingSourceVersion = calendarEvent.ChangeKey;

            // If the import omitted a change key, still refresh the row so any previously stored version token is cleared instead of becoming misleading.
            bool shouldUpdate = existing is not null
                && (string.IsNullOrWhiteSpace(incomingSourceVersion)
                    || SourceVersionDecider.ShouldReplace(existing.SourceVersion, incomingSourceVersion)
                    || SourceVersionDecider.ShouldBackfillTracking(existing.SourceReference, existing.SourceVersion, sourceReference, incomingSourceVersion));
            if (existing is not null && !shouldUpdate)
            {
                skippedCount++;
                continue;
            }

            var convertedInteractions = await calendarEventConversionProcessor.ConvertAsync([calendarEvent], cancellationToken);
            if (convertedInteractions.Count == 0)
            {
                skippedCount++;
                continue;
            }

            var converted = convertedInteractions[0];
            if (existing is null)
            {
                await dbContext.Interactions.AddAsync(converted, cancellationToken);
                createdCount++;
                continue;
            }

            var trackedExisting = await dbContext.Interactions
                .Include(interaction => interaction.Participations)
                .Include(interaction => interaction.Notes)
                .Include(interaction => interaction.Attributes)
                .SingleAsync(interaction => interaction.Id == existing.Id, cancellationToken);
            UpdateInteraction(trackedExisting, converted);
            updatedCount++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        logger.LogInformation(
            "Finished calendar event conversion: created {CreatedCount}, updated {UpdatedCount}, skipped {SkippedCount}.",
            createdCount,
            updatedCount,
            skippedCount);

        return (calendarEvents.Count, createdCount, updatedCount, skippedCount);
    }

    /// <summary>
    /// Replaces only conversion-owned deterministic event state while preserving refinement output.
    /// </summary>
    private void UpdateInteraction(InteractionEntity existing, InteractionEntity converted)
    {
        existing.Type = converted.Type;
        existing.Title = converted.Title;
        existing.Description = converted.Description;
        existing.StartedAtUtc = converted.StartedAtUtc;
        existing.EndedAtUtc = converted.EndedAtUtc;
        existing.IsConfidential = converted.IsConfidential;
        existing.IsIrrelevant = converted.IsIrrelevant;
        existing.NeedsEnrichment = converted.NeedsEnrichment;
        existing.SourceMethod = converted.SourceMethod;
        existing.SourceKind = converted.SourceKind;
        existing.SourceConfidence = converted.SourceConfidence;
        existing.SourceEvidence = converted.SourceEvidence;
        existing.SourceReference = converted.SourceReference;
        existing.SourceVersion = converted.SourceVersion;

        SyncParticipations(existing, converted.Participations);
        SyncNotes(existing, converted.Notes);
        SyncAttributes(existing, converted.Attributes);
    }

    private void SyncParticipations(InteractionEntity existing, ICollection<ParticipationEntity> desiredParticipations)
    {
        // Calendar conversion owns only deterministic event participations; refinement-added links such as mentions must survive untouched.
        foreach (var stale in existing.Participations
                     .Where(participation => participation.SourceKind == DataSourceKind.CalendarEvent && participation.SourceMethod == DataSourceMethod.Deterministic)
                     .ToList())
        {
            dbContext.Participations.Remove(stale);
        }

        foreach (var desired in desiredParticipations)
        {
            desired.InteractionId = existing.Id;
            existing.Participations.Add(desired);
        }
    }

    private void SyncNotes(InteractionEntity existing, ICollection<InteractionNoteEntity> desiredNotes)
    {
        // Deterministic event notes are fully replaced on each refresh so the stored rows reflect the current raw event snapshot exactly.
        foreach (var stale in existing.Notes
                     .Where(note => note.SourceKind == DataSourceKind.CalendarEvent && note.SourceMethod == DataSourceMethod.Deterministic)
                     .ToList())
        {
            dbContext.InteractionNotes.Remove(stale);
        }

        foreach (var desired in desiredNotes)
        {
            desired.InteractionId = existing.Id;
            existing.Notes.Add(desired);
        }
    }

    private void SyncAttributes(InteractionEntity existing, ICollection<InteractionAttributeEntity> desiredAttributes)
    {
        // Deterministic event attributes follow the same desired-state contract as notes and participations.
        foreach (var stale in existing.Attributes
                     .Where(attribute => attribute.SourceKind == DataSourceKind.CalendarEvent && attribute.SourceMethod == DataSourceMethod.Deterministic)
                     .ToList())
        {
            dbContext.InteractionAttributes.Remove(stale);
        }

        foreach (var desired in desiredAttributes)
        {
            desired.InteractionId = existing.Id;
            existing.Attributes.Add(desired);
        }
    }
}
