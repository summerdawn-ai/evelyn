using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Graph;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Loads only the records needed for the selected task. Null means a production eligibility check skipped the case.
/// </summary>
internal sealed class PromptBuilder(IServiceProvider services)
{
    private readonly EvelynGraphDbContext db = services.GetRequiredService<EvelynGraphDbContext>();
    private readonly ContactPromptBuilder contacts = services.GetRequiredService<ContactPromptBuilder>();

    public async Task<PreparedRun.Message[]?> BuildAsync(Scenario scenario, Scenario.Input input, CancellationToken token)
    {
        if (input.Messages is { } messages)
        {
            if (scenario.Agent is not (AgentKeys.Assistant or AgentKeys.Federation) ||
                input is not { Question: null, InteractionId: null, ContactId: null, IdentityId: null })
            {
                throw new InvalidDataException("Only assistant and federation cases can use messages instead of a question or record ID.");
            }
            return messages;
        }

        if (new[] { input.Question, input.InteractionId, input.ContactId, input.IdentityId }.Count(s => !string.IsNullOrWhiteSpace(s)) != 1)
        {
            throw new InvalidDataException("Each case needs exactly one question or record ID.");
        }

        // Several agents accept the same record ID. The scenario selects the worker whose prompt we need.
        string? prompt = scenario.Agent switch
        {
            AgentKeys.Assistant or AgentKeys.Federation when input.Question is { } question =>
                string.IsNullOrWhiteSpace(scenario.Context) ? question : $"{scenario.Context}\n\n{question}",
            AgentKeys.ContactDeduplication when input.IdentityId is { } id => await IdentityAsync(id, token),
            AgentKeys.ContactAttribution or AgentKeys.ContactRollup or AgentKeys.ContactEnrichment when input.ContactId is { } id =>
                await ContactAsync(scenario.Agent, id, token),
            AgentKeys.EventImportanceFilter or AgentKeys.EventEnrichment or AgentKeys.ConversationImportanceFilter or
                AgentKeys.ConversationEnrichment or AgentKeys.PrivacyFilter when input.InteractionId is { } id =>
                await InteractionAsync(scenario.Agent, id, token),
            _ => throw new InvalidDataException($"Invalid input for agent '{scenario.Agent}'.")
        };
        return prompt is null ? null : [new("user", prompt)];
    }

    private async Task<string?> InteractionAsync(string agent, string id, CancellationToken token)
    {
        var interaction = await db.Interactions.AsNoTracking()
            .Include(item => item.Attributes.Where(attribute => attribute.Type == AttributeType.Topic))
            .Include(i => i.Participations).ThenInclude(p => p.ContactIdentity).ThenInclude(i => i.Contact)
            .SingleAsync(i => i.Id == id, token);
        bool calendar = interaction.Type == InteractionType.CalendarEvent;
        if (agent != AgentKeys.PrivacyFilter && calendar != (agent is AgentKeys.EventImportanceFilter or AgentKeys.EventEnrichment))
        {
            throw new InvalidDataException($"Interaction '{id}' is incompatible with '{agent}'.");
        }

        // Follow the graph record back to its raw content so each production builder applies its own preview limits.
        var source = SourceReferenceCodec.TryParse(interaction.SourceKind, interaction.SourceReference)
            ?? throw new InvalidDataException($"Missing source reference for '{id}'.");
        var raw = await services.GetRequiredService<IInteractionRawContentLoader>().LoadAsync(source, token);
        var builder = services.GetRequiredService<InteractionPromptBuilder>();
        return agent is AgentKeys.ConversationEnrichment or AgentKeys.EventEnrichment
            ? builder.BuildEnrichmentPrompt(interaction, raw)
            : builder.BuildFilterPrompt(interaction, raw);
    }

    private async Task<string?> IdentityAsync(string id, CancellationToken token)
    {
        var identity = await db.ContactIdentities.AsNoTracking().Include(i => i.Participations).ThenInclude(p => p.Interaction)
            .SingleAsync(i => i.Id == id, token);
        // Skip identities already linked to a contact or still waiting for interaction enrichment.
        if (!string.IsNullOrWhiteSpace(identity.ContactId) || identity.Participations.Any(p => p.Interaction.NeedsEnrichment))
        {
            return null;
        }

        var context = ContactDeduplicationWorker.BuildContext(identity);
        return context.CandidateInteractions.Count == 0 && ContactDeduplicationWorker.IsEligibleForDeletion(identity)
            ? null : contacts.BuildDeduplicationPrompt(context);
    }

    private async Task<string?> ContactAsync(string agent, string id, CancellationToken token)
    {
        var contact = await db.Contacts.AsNoTracking().Include(c => c.Identities).Include(c => c.Attributes).Include(c => c.Notes)
            .SingleAsync(c => c.Id == id, token);
        if (agent == AgentKeys.ContactEnrichment)
        {
            var context = await ContactEnrichmentWorker.BuildContactContextAsync(contact, services.GetRequiredService<IEvelynRawRepository>(), token);
            return ContactEnrichmentWorker.HasContactSourceMaterial(context) ? contacts.BuildEnrichmentPrompt(context) : null;
        }

        var linked = await Interactions().Where(i => i.Participations.Any(p => p.ContactIdentity.ContactId == id))
            .OrderBy(i => i.StartedAtUtc ?? i.EndedAtUtc).ThenBy(i => i.CreatedUtc).ThenBy(i => i.Id).ToListAsync(token);
        if (agent == AgentKeys.ContactAttribution)
        {
            return await AttributionAsync(contact, linked, token);
        }

        // Rollup waits for all linked interactions but includes only relevant, nonconfidential ones.
        var visible = linked.Where(i => !i.IsConfidential && !i.IsIrrelevant).ToArray();
        return linked.Any(i => i.NeedsEnrichment) || visible.Length == 0
            ? null : contacts.BuildRollupPrompt(new(contact, visible, DateTime.UtcNow));
    }

    private IQueryable<InteractionEntity> Interactions() => db.Interactions.AsNoTracking()
        .Include(i => i.Attributes).Include(i => i.Notes).Include(i => i.Participations).ThenInclude(p => p.ContactIdentity);

    private async Task<string?> AttributionAsync(ContactEntity contact, List<InteractionEntity> linked, CancellationToken token)
    {
        var identity = ContactAttributionWorker.GetLinkedInIdentity(contact);
        if (identity?.SourceCreatedUtc is not { } connected)
        {
            return null;
        }

        var day = connected.Date;
        var start = day.AddDays(-ContactAttributionWorker.AttributionWindowDays);
        var end = day.AddDays(1);
        // Exclude earlier guesses for this identity so they cannot count as independent evidence of a meeting.
        var proven = linked.Where(i => i.Participations.Any(p =>
            p.ContactIdentity.ContactId == contact.Id && !ContactAttributionWorker.IsInferredAttribution(p, identity.Id))).ToArray();
        if (ContactAttributionWorker.HasEarlierIdentity(contact, identity.Id, day) || ContactAttributionWorker.HasEarlierInteraction(proven, day)
            || ContactAttributionWorker.HasInteractionInWindow(proven, start, end))
        {
            return null;
        }

        // Search all eligible calendar events in the window. The event we want may have no link to this contact yet.
        var events = await Interactions().Where(i => i.Type == InteractionType.CalendarEvent && !i.NeedsEnrichment && !i.IsConfidential && !i.IsIrrelevant)
            .ToListAsync(token);
        var candidates = events.Where(i => ContactAttributionWorker.IsTimestampInWindow(ContactAttributionWorker.ParseInteractionTimestamp(i), start, end))
            .OrderBy(ContactAttributionWorker.ParseInteractionTimestamp).ThenBy(i => i.Id, StringComparer.Ordinal).ToArray();
        return candidates.Length == 0 ? null
            : contacts.BuildAttributionPrompt(new(contact, identity, day.ToString("O"), start.ToString("O"), end.ToString("O"), candidates));
    }
}
