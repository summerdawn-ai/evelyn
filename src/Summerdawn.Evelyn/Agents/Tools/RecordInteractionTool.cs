using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Binds the write to the contact resolved from this owner turn. No model-supplied fields,
/// source references, dates or participant identifiers can enter the graph.
/// </summary>
internal static class RecordInteractionTool
{
    internal const string Name = "record_interaction";

    internal static AIFunction Bind(EvelynDerivedDbContext db, IInteractionWriteAccess access, string contactId, string displayName, string evidence)
    {
        async Task<Receipt> RecordInteraction(CancellationToken cancellationToken)
        {
            if (!access.IsOwner)
            {
                throw new UnauthorizedAccessException();
            }

            // The caller holds the SQLite write transaction across lookup, duplicate checks and save.
            // The UTC bucket is a retry key only. There is no owner time zone in the current profile.
            var now = DateTime.UtcNow;
            string reference = JsonSerializer.Serialize(new { operation = Name, meal = "lunch", contactId, captureDayUtc = DateOnly.FromDateTime(now) });
            var cutoff = now.AddHours(-18);
            var latest = now.AddHours(6);
            bool possibleDuplicate = await db.Interactions.AnyAsync(i =>
                (i.SourceKind == DataSourceKind.User && i.SourceReference == reference) ||
                ((i.Type == InteractionType.CalendarEvent || i.Type == InteractionType.Manual) &&
                 (i.StartedAtUtc ?? i.CreatedUtc) >= cutoff && (i.StartedAtUtc ?? i.CreatedUtc) <= latest &&
                 (i.Participations.Any(p => p.ContactIdentity.ContactId == contactId) ||
                  (i.Type == InteractionType.CalendarEvent && EF.Functions.Like(i.Title, "%lunch%")) ||
                  i.Title == "Lunch with " + displayName)), cancellationToken);
            if (possibleDuplicate)
            {
                return new("possible_duplicate", null, null, null);
            }

            // A mention preserves the label without fabricating a participant email address.
            var identity = await db.ContactIdentities
                .Where(i => i.ContactId == contactId && i.Type == ContactIdentityType.InteractionMention &&
                    i.SourceKind == DataSourceKind.User && i.SourceMethod == DataSourceMethod.Manual)
                .OrderBy(i => i.Id).FirstOrDefaultAsync(cancellationToken);
            if (identity is null)
            {
                identity = new ContactIdentityEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = contactId,
                    Type = ContactIdentityType.InteractionMention,
                    Value = displayName,
                    DisplayName = displayName,
                    SourceKind = DataSourceKind.User,
                    SourceMethod = DataSourceMethod.Manual,
                    SourceEvidence = evidence,
                    SourceReference = JsonSerializer.Serialize(new { manualContactId = contactId })
                };
                db.ContactIdentities.Add(identity);
            }

            var interaction = new InteractionEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                Type = InteractionType.Manual,
                Title = $"Lunch with {displayName}",
                SourceKind = DataSourceKind.User,
                SourceMethod = DataSourceMethod.Manual,
                SourceEvidence = evidence,
                SourceReference = reference,
                // The enrichment worker only supports imported source references today.
                NeedsEnrichment = false
            };
            db.Interactions.Add(interaction);
            db.Participations.Add(new ParticipationEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                InteractionId = interaction.Id,
                ContactIdentityId = identity.Id,
                SourceKind = DataSourceKind.User,
                SourceMethod = DataSourceMethod.Manual,
                SourceEvidence = evidence
            });
            await db.SaveChangesAsync(cancellationToken);
            return new("created", interaction.Id, contactId, interaction.Title);
        }

        return AIFunctionFactory.Create(RecordInteraction, name: Name, description: "Record the owner's resolved lunch with one known contact in Evelyn.");
    }

    private sealed record Receipt(string Status, string? InteractionId, string? ContactId, string? Title);
}
