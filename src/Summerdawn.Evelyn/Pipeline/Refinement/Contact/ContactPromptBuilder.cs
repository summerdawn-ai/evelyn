using System.Text;
using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.JsonHelper;
using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Builds contact refinement prompts from the available derived contact state and source-backed records.
/// </summary>
internal sealed class ContactPromptBuilder
{
    /// <summary>
    /// Builds the contact enrichment prompt from the saved profile and available source evidence.
    /// </summary>
    /// <remarks>
    /// The evidence includes profile identities, available Microsoft and LinkedIn records, and other sources' attributes and notes.
    /// The final JSON contains the canonical details, summary, attributes and notes the agent replaces.
    /// It preserves the full saved values even when cleanup has removed the original records.
    /// </remarks>
    public string BuildEnrichmentPrompt(ContactEnrichmentContext context)
    {
        var builder = new StringBuilder();
        var contact = context.Contact;
        builder.AppendSection("Source-Backed Identities");
        AppendIdentities(builder, contact.Identities);

        builder.AppendSection("Current Attributes");
        AppendAttributes(builder, contact.Attributes.Where(attribute => attribute.SourceKind != DataSourceKind.ContactEnrichment));

        builder.AppendSection("Current Notes");
        AppendNotes(builder, contact.Notes.Where(note => note.SourceKind != DataSourceKind.ContactEnrichment));

        builder.AppendSection("Microsoft Contact");
        if (context.RawMicrosoftContact is null)
        {
            builder.AppendLine("Unavailable.");
        }
        else
        {
            builder.AppendIfPresent("Display name", context.RawMicrosoftContact.DisplayName);
            builder.AppendIfPresent("Given name", context.RawMicrosoftContact.GivenName);
            builder.AppendIfPresent("Family name", context.RawMicrosoftContact.Surname);
            builder.AppendIfPresent("Company", context.RawMicrosoftContact.CompanyName);
            builder.AppendIfPresent("Job title", context.RawMicrosoftContact.JobTitle);
            if (!string.IsNullOrWhiteSpace(context.RawMicrosoftContact.CategoriesJson))
            {
                builder.AppendList("Categories", ParseAndCleanStringArray(context.RawMicrosoftContact.CategoriesJson));
            }

            builder.AppendIfPresent("Created at UTC", context.RawMicrosoftContact.CreatedAtUtc, "O");
            builder.AppendIfPresent("Last modified at UTC", context.RawMicrosoftContact.LastModifiedAtUtc, "O");
            builder.AppendIfPresent("Personal notes", NormalizeMultiline(context.RawMicrosoftContact.PersonalNotes));
        }

        builder.AppendSection("LinkedIn Connection");
        if (context.RawLinkedInConnection is null)
        {
            builder.AppendLine("Unavailable.");
        }
        else
        {
            builder.AppendIfPresent("Full name", context.RawLinkedInConnection.FullName);
            builder.AppendIfPresent("First name", context.RawLinkedInConnection.FirstName);
            builder.AppendIfPresent("Last name", context.RawLinkedInConnection.LastName);
            builder.AppendIfPresent("Company", context.RawLinkedInConnection.Company);
            builder.AppendIfPresent("Position", context.RawLinkedInConnection.Position);
            builder.AppendIfPresent("Connected on", context.RawLinkedInConnection.ConnectedOn, "yyyy-MM-dd");
            builder.AppendIfPresent("Email address", context.RawLinkedInConnection.EmailAddress);
        }

        // Only include rows this agent replaces. Other sources remain evidence even if they describe the same fact.
        builder.AppendSection("Saved Contact Profile");
        builder.Append(JsonSerializer.Serialize(new
        {
            contact = new { contact.DisplayName, contact.GivenName, contact.FamilyName, contact.PrimaryCompany, contact.PrimaryTitle },
            contact.Summary,
            attributes = contact.Attributes
                .Where(attribute => attribute.SourceKind == DataSourceKind.ContactEnrichment)
                .OrderBy(attribute => attribute.Type)
                .ThenBy(attribute => attribute.Relation)
                .ThenBy(attribute => attribute.Value)
                .Select(attribute => new { type = attribute.Type.ToString(), attribute.Value, attribute.Relation, stability = attribute.Stability.ToString() }),
            notes = contact.Notes
                .Where(note => note.SourceKind == DataSourceKind.ContactEnrichment)
                .OrderBy(note => note.CreatedUtc)
                .Select(note => new { type = note.Type.ToString(), note.Text }),
        }, JsonSerializerOptions.Web));

        return builder.ToString();
    }

    /// <summary>
    /// Builds the contact matching prompt from an unresolved identity, its source evidence and up to six recent visible interactions.
    /// </summary>
    public string BuildDeduplicationPrompt(ContactDeduplicationContext context)
    {
        var builder = new StringBuilder();
        builder.AppendSection("Unresolved Identity");
        AppendDeduplicationIdentity(builder, context.CandidateIdentity, context.CandidateInteractions);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the attribution prompt from a LinkedIn contact and calendar events that might explain how the user met them.
    /// </summary>
    /// <remarks>
    /// The connection date and candidate window provide the timeline. The contact profile and selected attributes
    /// help the agent compare the events using their summaries, participation counts, attributes and notes.
    /// </remarks>
    public string BuildAttributionPrompt(ContactAttributionContext context)
    {
        var builder = new StringBuilder();
        builder.AppendSection("Contact Attribution Candidate");
        builder.AppendLine($"Contact ID: {context.Contact.Id}");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        builder.AppendIfPresent("Given name", context.Contact.GivenName);
        builder.AppendIfPresent("Family name", context.Contact.FamilyName);
        builder.AppendIfPresent("Primary company", context.Contact.PrimaryCompany);
        builder.AppendIfPresent("Primary title", context.Contact.PrimaryTitle);
        builder.AppendIfPresent("Current summary", NormalizeMultiline(context.Contact.Summary));
        builder.AppendLine($"LinkedIn identity ID: {context.LinkedInIdentity.Id}");
        builder.AppendIfPresent("LinkedIn profile URL", context.LinkedInIdentity.Value);
        builder.AppendLine($"LinkedIn connection date UTC: {context.LinkedInConnectionDateUtc}");
        builder.AppendLine($"Candidate window start UTC: {context.WindowStartUtc}");
        builder.AppendLine($"Candidate window end UTC (exclusive): {context.WindowEndExclusiveUtc}");

        builder.AppendSection("Contact Interests and Durable Hints");
        AppendAttributionHints(builder, context.Contact);

        builder.AppendSection("Candidate Calendar Events");
        AppendAttributionCandidateEvents(builder, context.CandidateEvents);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the rollup prompt from the saved relationship assessment, history and visible interactions.
    /// </summary>
    /// <remarks>
    /// Includes the identity timeline, attributes and notes owned by rollup, and occurrence counts for interaction attributes.
    /// The history covers all supplied interactions, including evidence of how the contact was linked to each one.
    /// </remarks>
    public string BuildRollupPrompt(ContactRollupContext context)
    {
        var builder = new StringBuilder();
        builder.AppendSection("Current Contact Rollup State");
        builder.AppendLine($"Contact ID: {context.Contact.Id}");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        builder.AppendLine($"Current history: {NormalizeMultiline(context.Contact.History) ?? "Unavailable."}");
        builder.AppendLine($"Current relationship: {context.Contact.Relationship?.ToString() ?? "Unavailable."}");
        builder.AppendLine($"Current relationship strength: {context.Contact.RelationshipStrength?.ToString() ?? "Unavailable."}");
        builder.AppendLine($"Last rollup UTC: {context.Contact.LastRollupUtc?.ToString("O") ?? "Unavailable."}");
        builder.AppendIfPresent("Earliest dated identity UTC", GetEarliestIdentityTimestamp(context.Contact.Identities), "O");
        builder.AppendIfPresent("Earliest Microsoft contact identity UTC", GetEarliestIdentityTimestamp(context.Contact.Identities, ContactIdentityType.MicrosoftContactId), "O");
        builder.AppendIfPresent("Earliest LinkedIn connection UTC", GetEarliestIdentityTimestamp(context.Contact.Identities, ContactIdentityType.LinkedInProfileUrl), "O");

        builder.AppendSection("Identity Timeline");
        AppendIdentityTimeline(builder, context.Contact.Identities);

        builder.AppendSection("Current Contact Rollup Attributes");
        AppendRollupOwnedAttributes(builder, context.Contact.Attributes);

        builder.AppendSection("Current Contact Rollup Notes");
        AppendRollupOwnedNotes(builder, context.Contact.Notes);

        builder.AppendSection("Aggregated Interaction Attributes");
        AppendAggregatedInteractionAttributes(builder, context.AggregatedInteractionAttributes);

        // The last rollup date provides context. Earlier interactions still contribute to the relationship history.
        builder.AppendSection("Interaction History");
        AppendInteractionHistory(builder, context.Contact.Id, context.VisibleInteractions);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Appends the contact-level identities that are safe to show to the contact-enrichment agent.
    /// </summary>
    private static void AppendIdentities(StringBuilder builder, IEnumerable<ContactIdentityEntity> identities)
    {
        var ordered = identities
            .Where(IdentityHelper.IsContactProfileIdentity)
            .OrderBy(identity => identity.Type)
            .ThenBy(identity => identity.SourceCreatedUtc)
            .ThenBy(identity => identity.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ordered.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var identity in ordered)
        {
            builder.AppendLine($"- Type: {identity.Type}");
            builder.AppendIfPresent("  Display name", identity.DisplayName);
            builder.AppendIfPresent("  Value", identity.Value);
            builder.AppendLine($"  Source: {identity.SourceKind}");
            builder.AppendIfPresent("  Source created UTC", identity.SourceCreatedUtc, "O");
        }
    }

    /// <summary>
    /// Appends attributes from other sources so the agent can avoid duplicating them.
    /// </summary>
    private static void AppendAttributes(StringBuilder builder, IEnumerable<ContactAttributeEntity> attributes)
    {
        var ordered = attributes
            .OrderBy(attribute => attribute.SourceKind)
            .ThenBy(attribute => attribute.Type)
            .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
            .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ordered.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var attribute in ordered)
        {
            builder.AppendLine($"- Source: {attribute.SourceKind}; Type: {attribute.Type}; Relation: {attribute.Relation ?? "None"}; " +
                $"Value: {attribute.Value}; Stability: {attribute.Stability}");
        }
    }

    /// <summary>
    /// Appends notes from other sources as evidence the agent can use but cannot edit.
    /// </summary>
    private static void AppendNotes(StringBuilder builder, IEnumerable<ContactNoteEntity> notes)
    {
        var ordered = notes
            .OrderBy(note => note.SourceKind)
            .ThenBy(note => note.Type)
            .ThenBy(note => note.CreatedUtc)
            .ToArray();
        if (ordered.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var note in ordered)
        {
            // Dates help the agent weigh conflicting notes about facts that can change over time.
            builder.AppendLine($"- Source: {note.SourceKind}; Type: {note.Type}");
            builder.AppendLine($"  Created UTC: {note.CreatedUtc:O}; Last updated UTC: {note.LastUpdatedUtc:O}");
            builder.AppendLine($"  Text: {NormalizeMultiline(note.Text)}");
        }
    }

    /// <summary>
    /// Appends the prompt section for one unresolved identity and its visible interaction evidence.
    /// </summary>
    private static void AppendDeduplicationIdentity(StringBuilder builder, ContactIdentityEntity identity, IReadOnlyList<InteractionEntity> interactions)
    {
        builder.AppendLine($"Identity ID: {identity.Id}");
        builder.AppendLine($"Type: {identity.Type}");
        builder.AppendIfPresent("Display name", identity.DisplayName);
        builder.AppendIfPresent("Value", identity.Value);
        builder.AppendLine($"Source: {identity.SourceKind} via {identity.SourceMethod}");
        builder.AppendIfPresent("Source evidence", identity.SourceEvidence);
        builder.AppendLine($"Resolved contact ID: {identity.ContactId ?? "None."}");

        builder.AppendSection("Visible Interactions");
        if (interactions.Count == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        builder.AppendLine($"Interaction count: {interactions.Count}");
        foreach (var interaction in interactions
            .OrderByDescending(candidate => candidate.StartedAtUtc ?? candidate.EndedAtUtc)
            .ThenBy(candidate => candidate.Id, StringComparer.Ordinal)
            .Take(6))
        {
            string label = GetLabel(interaction);
            string? timeframe = BuildDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc);
            builder.AppendLine($"- Interaction type: {interaction.Type}");
            builder.AppendIfPresent("  Date range", timeframe);
            builder.AppendLine($"  Title: {NormalizeWhitespace(label)}");
        }
    }

    /// <summary>
    /// Appends contact attributes that may connect the person to a candidate event.
    /// </summary>
    private static void AppendAttributionHints(StringBuilder builder, ContactEntity contact)
    {
        var hints = contact.Attributes
            .Where(attribute => attribute.Type is AttributeType.Topic or AttributeType.Organization or AttributeType.Location or AttributeType.Occupation)
            .OrderBy(attribute => attribute.Type)
            .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
            .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (hints.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var hint in hints)
        {
            builder.AppendLine($"- Type: {hint.Type}; Relation: {hint.Relation ?? "None"}; Value: {hint.Value}");
        }
    }

    /// <summary>
    /// Appends the candidate events that the attribution agent should review before it decides whether one is plausible.
    /// </summary>
    private static void AppendAttributionCandidateEvents(StringBuilder builder, IReadOnlyList<InteractionEntity> candidateEvents)
    {
        if (candidateEvents.Count == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var interaction in candidateEvents)
        {
            string label = GetLabel(interaction);
            builder.AppendLine($"- Event ID: {interaction.Id}");
            builder.AppendLine($"  Date UTC: {(interaction.StartedAtUtc ?? interaction.EndedAtUtc)?.ToString("O") ?? "Unavailable."}");
            builder.AppendLine($"  Title: {Truncate(NormalizeMultiline(label), 300)}");

            string? summary = NormalizeMultiline(interaction.Summary);
            if (!string.IsNullOrWhiteSpace(summary))
            {
                builder.AppendLine($"  Summary: {Truncate(summary, 500)}");
            }

            builder.AppendLine($"  Existing participations: {interaction.Participations.Count}");
            foreach (var attribute in interaction.Attributes
                         .Where(attribute => !string.IsNullOrWhiteSpace(attribute.Value))
                         .OrderBy(attribute => attribute.Type)
                         .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase))
            {
                builder.AppendLine($"  - Attribute: {attribute.Type}; Relation: {attribute.Relation ?? "None"}; Value: {attribute.Value}");
            }

            foreach (var note in interaction.Notes
                         .Where(note => !string.IsNullOrWhiteSpace(note.Text))
                         .OrderBy(note => note.Type)
                         .ThenBy(note => note.CreatedUtc))
            {
                builder.AppendLine($"  - Note ({note.Type}): {Truncate(NormalizeMultiline(note.Text), 500)}");
            }
        }
    }

    /// <summary>
    /// Appends the dated identity rows that can bound rollup claims about when the relationship began.
    /// </summary>
    private static void AppendIdentityTimeline(StringBuilder builder, IEnumerable<ContactIdentityEntity> identities)
    {
        var datedIdentities = identities
            .Where(identity => identity.SourceCreatedUtc is not null)
            .OrderBy(identity => identity.SourceCreatedUtc)
            .ThenBy(identity => identity.Type)
            .ThenBy(identity => identity.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (datedIdentities.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var identity in datedIdentities)
        {
            builder.AppendLine($"- Source created UTC: {identity.SourceCreatedUtc:O}; Type: {identity.Type}");
            builder.AppendIfPresent("  Display name", identity.DisplayName);
            builder.AppendIfPresent("  Value", identity.Value);
        }
    }

    /// <summary>
    /// Appends only contact attributes currently owned by contact rollup.
    /// </summary>
    private static void AppendRollupOwnedAttributes(StringBuilder builder, IEnumerable<ContactAttributeEntity> attributes)
    {
        var rollupAttributes = attributes
            .Where(attribute => attribute.SourceKind == DataSourceKind.ContactRollup)
            .OrderBy(attribute => attribute.Type)
            .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
            .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (rollupAttributes.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var attribute in rollupAttributes)
        {
            builder.AppendLine($"- Type: {attribute.Type}; Relation: {attribute.Relation ?? "None"}; Value: {attribute.Value}; Stability: {attribute.Stability}");
        }
    }

    /// <summary>
    /// Appends only contact notes currently owned by contact rollup.
    /// </summary>
    private static void AppendRollupOwnedNotes(StringBuilder builder, IEnumerable<ContactNoteEntity> notes)
    {
        var rollupNotes = notes
            .Where(note => note.SourceKind == DataSourceKind.ContactRollup)
            .OrderBy(note => note.Type)
            .ThenBy(note => note.CreatedUtc)
            .ToArray();
        if (rollupNotes.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var note in rollupNotes)
        {
            builder.AppendLine($"- Note ({note.Type}): {Truncate(NormalizeMultiline(note.Text), 500)}");
        }
    }

    /// <summary>
    /// Appends grouped interaction attributes with occurrence counts.
    /// </summary>
    private static void AppendAggregatedInteractionAttributes(StringBuilder builder, IReadOnlyList<InteractionAttributeAggregate> aggregatedAttributes)
    {
        if (aggregatedAttributes.Count == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var aggregate in aggregatedAttributes)
        {
            builder.AppendLine($"- Type: {aggregate.Type}; Relation: {aggregate.Relation ?? "None"}; Value: {aggregate.Value}; Count: {aggregate.Occurrences}");
        }
    }

    /// <summary>
    /// Appends the full visible interaction history with date, title, summary, and interaction-scoped notes.
    /// </summary>
    private static void AppendInteractionHistory(StringBuilder builder, string contactId, IReadOnlyList<InteractionEntity> interactions)
    {
        if (interactions.Count == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var interaction in interactions)
        {
            string when = (interaction.StartedAtUtc ?? interaction.EndedAtUtc)?.ToString("O") ?? "Unavailable.";
            string label = GetLabel(interaction);
            builder.AppendLine($"- Date UTC: {when}; Interaction type: {interaction.Type}");
            builder.AppendLine($"  Title: {Truncate(NormalizeMultiline(label), 300)}");

            string? summary = NormalizeMultiline(interaction.Summary);
            if (!string.IsNullOrWhiteSpace(summary))
            {
                builder.AppendLine($"  Summary: {Truncate(summary, 500)}");
            }

            var interactionAttributes = interaction.Attributes
                .Where(attribute => !string.IsNullOrWhiteSpace(attribute.Value))
                .OrderBy(attribute => attribute.Type)
                .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
                .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            foreach (var attribute in interactionAttributes)
            {
                builder.AppendLine($"  - Attribute: {attribute.Type}; Relation: {attribute.Relation ?? "None"}; Value: {attribute.Value}");
            }

            var interactionNotes = interaction.Notes
                .Where(note => !string.IsNullOrWhiteSpace(note.Text))
                .OrderBy(note => note.Type)
                .ThenBy(note => note.CreatedUtc)
                .ToArray();
            foreach (var note in interactionNotes)
            {
                builder.AppendLine($"  - Note ({note.Type}): {Truncate(NormalizeMultiline(note.Text), 500)}");
            }

            var participations = interaction.Participations
                .Where(participation => participation.ContactIdentity.ContactId == contactId)
                .OrderBy(participation => participation.SourceMethod)
                .ThenBy(participation => participation.SourceKind)
                .ThenBy(participation => participation.ContactIdentity.Type)
                .ToArray();
            foreach (var participation in participations)
            {
                builder.AppendLine($"  - Participation: {participation.SourceMethod} via {participation.SourceKind}");
                builder.AppendLine($"    Identity type: {participation.ContactIdentity.Type}");
                builder.AppendIfPresent("    Value", participation.ContactIdentity.Value);
                builder.AppendIfPresent("    Display name", participation.ContactIdentity.DisplayName);
                builder.AppendLine($"    Confidence: {participation.SourceConfidence?.ToString("0.00") ?? "Unavailable."}");
                builder.AppendIfPresent("    Evidence", Truncate(NormalizeMultiline(participation.SourceEvidence), 300));
            }
        }
    }

    /// <summary>
    /// Chooses the best available interaction label using the preferred description, summary, then title order.
    /// </summary>
    private static string GetLabel(InteractionEntity interaction) =>
        interaction.Description ?? interaction.Summary ?? interaction.Title ?? "(no title/summary)";

    /// <summary>
    /// Gets the earliest source-created timestamp across the supplied identities, optionally filtered by type.
    /// </summary>
    private static DateTime? GetEarliestIdentityTimestamp(IEnumerable<ContactIdentityEntity> identities, ContactIdentityType? type = null) =>
        identities
            .Where(identity => type is null || identity.Type == type)
            .Where(identity => identity.SourceCreatedUtc is not null)
            .Min(identity => identity.SourceCreatedUtc);

    /// <summary>
    /// Builds a compact date range for one interaction.
    /// </summary>
    private static string? BuildDateRange(DateTime? startedOnUtc, DateTime? endedOnUtc)
    {
        if (startedOnUtc is null && endedOnUtc is null)
        {
            return null;
        }

        return $"{startedOnUtc?.ToString("O") ?? "?"} - {endedOnUtc?.ToString("O") ?? "present"}";
    }

    /// <summary>
    /// Flattens multi-line text blocks so prompt sections stay compact and predictable.
    /// </summary>
    private static string? NormalizeMultiline(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return string.Join(" ", value.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Truncates a long prompt field so repeated reruns do not send excessive prose.
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length <= maxLength)
        {
            return value;
        }

        return $"{value[..(maxLength - 1)].TrimEnd()}…";
    }
}
