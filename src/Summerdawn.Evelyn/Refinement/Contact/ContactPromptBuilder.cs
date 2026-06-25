using System.Text;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.JsonHelper;
using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds contact refinement prompts from the available derived contact state and source-backed profile data.
/// </summary>
public sealed class ContactPromptBuilder
{
    /// <summary>
    /// Builds the full prompt for one contact-enrichment agent call.
    /// </summary>
    /// <param name="context">The source data bundle for the contact.</param>
    /// <returns>The prompt text sent to the contact-enrichment agent.</returns>
    public string BuildEnrichmentPrompt(ContactEnrichmentContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Current derived contact");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        AppendIfPresent(builder, "Given name", context.Contact.GivenName);
        AppendIfPresent(builder, "Family name", context.Contact.FamilyName);
        AppendIfPresent(builder, "Primary company", context.Contact.PrimaryCompany);
        AppendIfPresent(builder, "Primary title", context.Contact.PrimaryTitle);
        AppendIfPresent(builder, "Current summary", NormalizeMultiline(context.Contact.Summary));
        builder.AppendLine($"Needs enrichment: {context.Contact.NeedsEnrichment}");
        builder.AppendLine($"Row created UTC: {context.Contact.CreatedUtc:O}");
        builder.AppendLine($"Row last updated UTC: {context.Contact.LastUpdatedUtc:O}");

        string[] linkedInUrls = context.Contact.Identities
            .Where(identity => identity.Type == ContactIdentityType.LinkedInProfileUrl)
            .Select(identity => identity.Value)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (linkedInUrls.Length > 0)
        {
            builder.AppendLine($"LinkedIn profile URLs: {string.Join(", ", linkedInUrls)}");
        }

        builder.AppendLine();
        builder.AppendLine("Source-backed identities");
        AppendIdentities(builder, context.Contact.Identities);

        builder.AppendLine();
        builder.AppendLine("Current attributes");
        AppendAttributes(builder, context.Contact.Attributes);

        builder.AppendLine();
        builder.AppendLine("Current notes");
        AppendNotes(builder, context.Contact.Notes);

        builder.AppendLine();
        builder.AppendLine("Outlook contact");
        if (context.RawOutlookContact is null)
        {
            builder.AppendLine("No raw Outlook contact was available.");
        }
        else
        {
            AppendIfPresent(builder, "Display name", context.RawOutlookContact.DisplayName);
            AppendIfPresent(builder, "Given name", context.RawOutlookContact.GivenName);
            AppendIfPresent(builder, "Family name", context.RawOutlookContact.Surname);
            AppendIfPresent(builder, "Company", context.RawOutlookContact.CompanyName);
            AppendIfPresent(builder, "Job title", context.RawOutlookContact.JobTitle);
            AppendIfPresent(builder, "Categories", JoinValues(ParseAndCleanStringArray(context.RawOutlookContact.CategoriesJson)));
            AppendIfPresent(builder, "Created at UTC", context.RawOutlookContact.CreatedAtUtc);
            AppendIfPresent(builder, "Last modified at UTC", context.RawOutlookContact.LastModifiedAtUtc);
            AppendIfPresent(builder, "Personal notes", NormalizeMultiline(context.RawOutlookContact.PersonalNotes));
        }

        builder.AppendLine();
        builder.AppendLine("LinkedIn connection");
        if (context.RawLinkedInConnection is null)
        {
            builder.AppendLine("No raw LinkedIn connection row was available.");
        }
        else
        {
            AppendIfPresent(builder, "Full name", context.RawLinkedInConnection.FullName);
            AppendIfPresent(builder, "First name", context.RawLinkedInConnection.FirstName);
            AppendIfPresent(builder, "Last name", context.RawLinkedInConnection.LastName);
            AppendIfPresent(builder, "Company", context.RawLinkedInConnection.Company);
            AppendIfPresent(builder, "Position", context.RawLinkedInConnection.Position);
            AppendIfPresent(builder, "Connected on", context.RawLinkedInConnection.ConnectedOn);
            AppendIfPresent(builder, "Email address", context.RawLinkedInConnection.EmailAddress);
        }

        builder.AppendLine();
        builder.AppendLine("Public LinkedIn profile");
        if (context.LinkedInProfile is null)
        {
            builder.AppendLine("No public LinkedIn profile was available.");
        }
        else
        {
            AppendProfile(builder, context.LinkedInProfile);
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the full prompt for one contact-deduplication agent call.
    /// </summary>
    public string BuildDeduplicationPrompt(ContactDeduplicationContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Unresolved identity");
        AppendDeduplicationIdentity(builder, context.CandidateIdentity, context.CandidateInteractions);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the full prompt for one contact-attribution agent call.
    /// </summary>
    public string BuildAttributionPrompt(ContactAttributionContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Contact attribution candidate");
        builder.AppendLine($"Contact id: {context.Contact.Id}");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        AppendIfPresent(builder, "Given name", context.Contact.GivenName);
        AppendIfPresent(builder, "Family name", context.Contact.FamilyName);
        AppendIfPresent(builder, "Primary company", context.Contact.PrimaryCompany);
        AppendIfPresent(builder, "Primary title", context.Contact.PrimaryTitle);
        AppendIfPresent(builder, "Current summary", NormalizeMultiline(context.Contact.Summary));
        builder.AppendLine($"LinkedIn identity id: {context.LinkedInIdentity.Id}");
        AppendIfPresent(builder, "LinkedIn profile URL", context.LinkedInIdentity.Value);
        builder.AppendLine($"LinkedIn connection date UTC: {context.LinkedInConnectionDateUtc}");
        builder.AppendLine($"Candidate window start UTC: {context.WindowStartUtc}");
        builder.AppendLine($"Candidate window end UTC (exclusive): {context.WindowEndExclusiveUtc}");

        builder.AppendLine();
        builder.AppendLine("Contact interests and durable hints");
        AppendAttributionHints(builder, context.Contact);

        builder.AppendLine();
        builder.AppendLine("Candidate calendar events");
        AppendAttributionCandidateEvents(builder, context.CandidateEvents);

        builder.AppendLine();
        builder.AppendLine("Guidance");
        builder.AppendLine("- Prefer broad, public, or semi-public events when the title or context suggests many likely attendees.");
        builder.AppendLine("- Be skeptical of narrow 1:1 meetings, coaching calls, operational reminders, or clearly unrelated events.");
        builder.AppendLine("- Use execute_sql only when you need more evidence than this prompt provides.");

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the full prompt for one contact-rollup agent call.
    /// </summary>
    public string BuildRollupPrompt(ContactRollupContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Current contact rollup state");
        builder.AppendLine($"Contact id: {context.Contact.Id}");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        AppendIfPresent(builder, "Current history", NormalizeMultiline(context.Contact.History));
        builder.AppendLine($"Current relationship: {context.Contact.Relationship?.ToString() ?? "null"}");
        builder.AppendLine($"Current relationship strength: {context.Contact.RelationshipStrength?.ToString() ?? "null"}");
        builder.AppendLine($"Last rollup UTC: {context.Contact.LastRollupUtc?.ToString("O") ?? "null"}");
        AppendIfPresent(builder, "Earliest dated identity UTC", GetEarliestIdentityTimestamp(context.Contact.Identities));
        AppendIfPresent(builder, "Earliest Outlook identity UTC", GetEarliestIdentityTimestamp(context.Contact.Identities, ContactIdentityType.OutlookContactId));
        AppendIfPresent(builder, "Earliest LinkedIn connection UTC", GetEarliestIdentityTimestamp(context.Contact.Identities, ContactIdentityType.LinkedInProfileUrl));

        builder.AppendLine();
        builder.AppendLine("Identity timeline");
        AppendIdentityTimeline(builder, context.Contact.Identities);

        builder.AppendLine();
        builder.AppendLine("Current contact rollup attributes");
        AppendRollupOwnedAttributes(builder, context.Contact.Attributes);

        builder.AppendLine();
        builder.AppendLine("Current contact rollup notes");
        AppendRollupOwnedNotes(builder, context.Contact.Notes);

        builder.AppendLine();
        builder.AppendLine("Aggregated interaction attributes (grouped with counts)");
        AppendAggregatedInteractionAttributes(builder, context.AggregatedInteractionAttributes);

        builder.AppendLine();
        builder.AppendLine("Interaction history");
        AppendInteractionHistory(builder, context.Contact.Id, context.VisibleInteractions);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Appends the contact-level identities that are safe to show to the contact-enrichment agent.
    /// </summary>
    private static void AppendIdentities(StringBuilder builder, IEnumerable<ContactIdentityEntity> identities)
    {
        var ordered = identities
            .Where(IsContactProfileIdentity)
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
            string label = identity.Type.ToString();
            string details = JoinValues(identity.DisplayName, identity.Value, identity.SourceKind.ToString(),
                identity.SourceCreatedUtc is null ? null : $"source-created {identity.SourceCreatedUtc}") ?? "Unspecified";
            builder.AppendLine($"- {label}: {details}");
        }
    }

    /// <summary>
    /// Determines whether one identity should be shown to the contact-enrichment agent.
    /// </summary>
    private static bool IsContactProfileIdentity(ContactIdentityEntity identity) =>
        identity.Type is ContactIdentityType.OutlookContactId or ContactIdentityType.LinkedInProfileUrl;

    /// <summary>
    /// Appends the current attribute list so the agent can avoid duplicating structured facts and preserve stable phrasing.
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
            builder.AppendLine($"- [{attribute.SourceKind}] {attribute.Type} / {attribute.Relation ?? "no-relation"} / {attribute.Value} / {attribute.Stability}");
        }
    }

    /// <summary>
    /// Appends the current note list so the agent can preserve stable phrasing when the evidence did not change.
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
            builder.AppendLine($"- [{note.SourceKind}] {note.Type}: {Truncate(NormalizeMultiline(note.Text), 500)}");
        }
    }

    /// <summary>
    /// Appends the structured public-profile fields that matter for prompt construction.
    /// </summary>
    private static void AppendProfile(StringBuilder builder, LinkedInProfile profile)
    {
        AppendIfPresent(builder, "Profile URL", profile.ProfileUrl);
        AppendIfPresent(builder, "Headline", profile.Headline);
        AppendIfPresent(builder, "Summary", NormalizeMultiline(profile.Summary));
        AppendIfPresent(builder, "Location", profile.Location);
        AppendIfPresent(builder, "Industry", profile.Industry);

        if (profile.Positions.Count == 0)
        {
            builder.AppendLine("Employment history: none available.");
            return;
        }

        builder.AppendLine("Employment history:");
        foreach (var position in profile.Positions)
        {
            string role = position.Title ?? "Unspecified role";
            string companySuffix = !string.IsNullOrWhiteSpace(position.CompanyName) &&
                !string.Equals(position.CompanyName, position.Title, StringComparison.OrdinalIgnoreCase)
                ? $" @ {position.CompanyName}"
                : string.Empty;
            string? dateRange = BuildDateRange(position.StartedOn, position.EndedOn);
            builder.AppendLine($"- {role}{companySuffix}{(dateRange is null ? string.Empty : $" ({dateRange})")}");
            AppendIfPresent(builder, "  Description", Truncate(NormalizeMultiline(position.Description), 500));
            AppendIfPresent(builder, "  Location", position.Location);
        }
    }

    /// <summary>
    /// Appends the prompt section for one unresolved identity and its visible interaction evidence.
    /// </summary>
    private static void AppendDeduplicationIdentity(StringBuilder builder, ContactIdentityEntity identity, IReadOnlyList<InteractionEntity> interactions)
    {
        builder.AppendLine($"Id: {identity.Id}");
        builder.AppendLine($"Type: {identity.Type}");
        AppendIfPresent(builder, "Display name", identity.DisplayName);
        AppendIfPresent(builder, "Value", identity.Value);
        builder.AppendLine($"Source: {identity.SourceKind} via {identity.SourceMethod}");
        AppendIfPresent(builder, "Source evidence", identity.SourceEvidence);
        builder.AppendLine($"Resolved contact id: {identity.ContactId ?? "null"}");

        if (interactions.Count == 0)
        {
            builder.AppendLine("Visible interactions: none");
            return;
        }

        builder.AppendLine($"Visible interactions: {interactions.Count}");
        foreach (var interaction in interactions
            .OrderByDescending(candidate => candidate.StartedAtUtc ?? candidate.EndedAtUtc ?? DateTime.MinValue)
            .ThenBy(candidate => candidate.Id, StringComparer.Ordinal)
            .Take(6))
        {
            string label = GetLabel(interaction);
            string? timeframe = BuildDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc);
            builder.AppendLine(
                timeframe is null
                    ? $"- {interaction.Type}: {NormalizeWhitespace(label)}"
                    : $"- {interaction.Type} ({timeframe}): {NormalizeWhitespace(label)}");
        }
    }

    /// <summary>
    /// Appends summary-derived hints that can help the attribution agent judge candidate-event fit.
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
            builder.AppendLine($"- {hint.Type} / {hint.Relation ?? "no-relation"} / {hint.Value}");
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
            builder.AppendLine($"- Event id: {interaction.Id}");
            builder.AppendLine($"  When: {FormatUtc(interaction.StartedAtUtc ?? interaction.EndedAtUtc) ?? "unknown"}");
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
                builder.AppendLine($"  Attribute: {attribute.Type} / {attribute.Relation ?? "no-relation"} / {attribute.Value}");
            }

            foreach (var note in interaction.Notes
                         .Where(note => !string.IsNullOrWhiteSpace(note.Text))
                         .OrderBy(note => note.Type)
                         .ThenBy(note => note.CreatedUtc))
            {
                builder.AppendLine($"  Note ({note.Type}): {Truncate(NormalizeMultiline(note.Text), 500)}");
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
            string detail = JoinValues(identity.DisplayName, identity.Value) ?? "Unspecified";
            builder.AppendLine($"- {FormatUtc(identity.SourceCreatedUtc)}: {identity.Type} / {detail}");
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
            builder.AppendLine($"- {attribute.Type} / {attribute.Relation ?? "no-relation"} / {attribute.Value} / {attribute.Stability}");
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
            builder.AppendLine($"- {note.Type}: {Truncate(NormalizeMultiline(note.Text), 500)}");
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
            builder.AppendLine($"- {aggregate.Type} / {aggregate.Relation ?? "no-relation"} / {aggregate.Value} (count: {aggregate.Occurrences})");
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
            string when = FormatUtc(interaction.StartedAtUtc ?? interaction.EndedAtUtc) ?? "unknown";
            string label = GetLabel(interaction);
            builder.AppendLine($"- [{when}] {interaction.Type}: {Truncate(NormalizeMultiline(label), 300)}");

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
                builder.AppendLine($"  Attribute: {attribute.Type} / {attribute.Relation ?? "no-relation"} / {attribute.Value}");
            }

            var interactionNotes = interaction.Notes
                .Where(note => !string.IsNullOrWhiteSpace(note.Text))
                .OrderBy(note => note.Type)
                .ThenBy(note => note.CreatedUtc)
                .ToArray();
            foreach (var note in interactionNotes)
            {
                builder.AppendLine($"  Note ({note.Type}): {Truncate(NormalizeMultiline(note.Text), 500)}");
            }

            var participations = interaction.Participations
                .Where(participation => participation.ContactIdentity.ContactId == contactId)
                .OrderBy(participation => participation.SourceMethod)
                .ThenBy(participation => participation.SourceKind)
                .ThenBy(participation => participation.ContactIdentity.Type)
                .ToArray();
            foreach (var participation in participations)
            {
                string identityDetail = JoinValues(participation.ContactIdentity.Type.ToString(), participation.ContactIdentity.Value,
                    participation.ContactIdentity.DisplayName) ?? "unknown";
                string confidence = participation.SourceConfidence is null ? "unknown confidence" : $"confidence {participation.SourceConfidence:0.00}";
                string evidence = string.IsNullOrWhiteSpace(participation.SourceEvidence)
                    ? string.Empty
                    : $" / {Truncate(NormalizeMultiline(participation.SourceEvidence), 300)}";
                builder.AppendLine($"  Participation: {participation.SourceMethod} via {participation.SourceKind} / {identityDetail} / {confidence}{evidence}");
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
    private static string? GetEarliestIdentityTimestamp(IEnumerable<ContactIdentityEntity> identities, ContactIdentityType? type = null) =>
        identities
            .Where(identity => type is null || identity.Type == type)
            .Where(identity => identity.SourceCreatedUtc is not null)
            .OrderBy(identity => identity.SourceCreatedUtc)
            .Select(identity => FormatUtc(identity.SourceCreatedUtc))
            .FirstOrDefault();

    /// <summary>
    /// Formats a compact date range for one employment-history item.
    /// </summary>
    private static string? BuildDateRange(string? startedOn, string? endedOn)
    {
        if (string.IsNullOrWhiteSpace(startedOn) && string.IsNullOrWhiteSpace(endedOn))
        {
            return null;
        }

        return $"{startedOn ?? "?"} - {endedOn ?? "present"}";
    }

    /// <summary>
    /// Formats a compact date range for one UTC timestamp span.
    /// </summary>
    private static string? BuildDateRange(DateTime? startedOn, DateTime? endedOn)
    {
        if (startedOn is null && endedOn is null)
        {
            return null;
        }

        return $"{startedOn:yyyy-MM-dd} - {(endedOn is null ? "present" : endedOn.Value.ToString("yyyy-MM-dd"))}";
    }

    /// <summary>
    /// Formats a UTC timestamp for prompts.
    /// </summary>
    private static string? FormatUtc(DateTime? value) => value?.ToString("O");

    /// <summary>
    /// Appends a single labeled line when a value is present.
    /// </summary>
    private static void AppendIfPresent(StringBuilder builder, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.AppendLine($"{label}: {value.Trim()}");
        }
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
    /// Joins the supplied values into one comma-separated display string.
    /// </summary>
    private static string? JoinValues(params string?[] values)
    {
        string[] present = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToArray();
        return present.Length == 0 ? null : string.Join(", ", present);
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
