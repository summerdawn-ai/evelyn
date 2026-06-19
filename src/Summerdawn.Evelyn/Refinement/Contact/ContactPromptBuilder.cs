using System.Text;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;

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
            AppendIfPresent(builder, "Categories", JoinValues(ConversionHeuristics.ParseStringArray(context.RawOutlookContact.CategoriesJson)));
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
    /// Appends the contact-level identities that are safe to show to the contact-enrichment agent.
    /// </summary>
    private static void AppendIdentities(StringBuilder builder, IEnumerable<ContactIdentityEntity> identities)
    {
        var ordered = identities
            .Where(IsContactProfileIdentity)
            .OrderBy(identity => identity.Type)
            .ThenBy(identity => identity.SourceCreatedUtc, StringComparer.Ordinal)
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
            builder.AppendLine(
                $"- [{attribute.SourceKind}] {attribute.Type} / {attribute.Relation ?? "no-relation"} / {attribute.Value} / {attribute.Stability}" +
                $"{(attribute.ObservedUtc is null ? string.Empty : $" / observed {attribute.ObservedUtc:O}")}");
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
            .ThenBy(note => note.ObservedUtc)
            .ThenBy(note => note.CreatedUtc)
            .ToArray();
        if (ordered.Length == 0)
        {
            builder.AppendLine("None.");
            return;
        }

        foreach (var note in ordered)
        {
            string observed = note.ObservedUtc is null ? string.Empty : $" / observed {note.ObservedUtc:O}";
            builder.AppendLine($"- [{note.SourceKind}] {note.Type}{observed}: {Truncate(NormalizeMultiline(note.Text), 500)}");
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
            string role = ConversionHeuristics.BestNonEmpty(position.Title, position.CompanyName) ?? "Unspecified role";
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
            .OrderByDescending(candidate => candidate.StartedAtUtc ?? candidate.EndedAtUtc ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Id, StringComparer.Ordinal)
            .Take(6))
        {
            string label = ConversionHeuristics.BestNonEmpty(interaction.Title, interaction.Summary, interaction.Description) ?? interaction.Type.ToString();
            string? timeframe = BuildDateRange(interaction.StartedAtUtc, interaction.EndedAtUtc);
            builder.AppendLine(
                timeframe is null
                    ? $"- {interaction.Type}: {ConversionHeuristics.NormalizeWhitespace(label)}"
                    : $"- {interaction.Type} ({timeframe}): {ConversionHeuristics.NormalizeWhitespace(label)}");
        }
    }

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
