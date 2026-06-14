using System.Text;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds the contact-enrichment prompt from raw Outlook notes and optional LinkedIn profile data.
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
        builder.AppendLine("Contact");
        builder.AppendLine($"Display name: {context.Contact.DisplayName}");
        AppendIfPresent(builder, "Given name", context.Contact.GivenName);
        AppendIfPresent(builder, "Family name", context.Contact.FamilyName);
        AppendIfPresent(builder, "Primary company", context.Contact.PrimaryCompany);
        AppendIfPresent(builder, "Primary title", context.Contact.PrimaryTitle);

        string[] emails = context.Contact.Identities
            .Where(identity => identity.Type == ContactIdentityType.EmailAddress)
            .Select(identity => identity.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (emails.Length > 0)
        {
            builder.AppendLine($"Email identities: {string.Join(", ", emails)}");
        }

        string[] linkedInUrls = context.Contact.Identities
            .Where(identity => identity.Type == ContactIdentityType.LinkedInProfileUrl)
            .Select(identity => identity.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (linkedInUrls.Length > 0)
        {
            builder.AppendLine($"LinkedIn profile URLs: {string.Join(", ", linkedInUrls)}");
        }

        builder.AppendLine();
        builder.AppendLine("Outlook contact");
        if (context.RawOutlookContact is null)
        {
            builder.AppendLine("No raw Outlook contact was available.");
        }
        else
        {
            AppendIfPresent(builder, "Display name", context.RawOutlookContact.DisplayName);
            AppendIfPresent(builder, "Company", context.RawOutlookContact.CompanyName);
            AppendIfPresent(builder, "Job title", context.RawOutlookContact.JobTitle);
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
            AppendIfPresent(builder, "Company", context.RawLinkedInConnection.Company);
            AppendIfPresent(builder, "Position", context.RawLinkedInConnection.Position);
            AppendIfPresent(builder, "Connected on", context.RawLinkedInConnection.ConnectedOn);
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
        builder.AppendLine("Candidate contact");
        AppendDeduplicationContact(builder, context.Candidate, context.CandidateInteractions);
        builder.AppendLine();
        builder.AppendLine("Possible matches");

        if (context.PossibleMatches.Count == 0)
        {
            builder.AppendLine("None.");
        }
        else
        {
            foreach (var match in context.PossibleMatches.OrderBy(candidate => candidate.Id, StringComparer.Ordinal))
            {
                builder.AppendLine();
                builder.AppendLine($"Match option: {match.Id}");
                context.MatchInteractions.TryGetValue(match.Id, out var interactions);
                AppendDeduplicationContact(builder, match, interactions ?? []);
            }
        }

        return builder.ToString().TrimEnd();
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
            AppendIfPresent(builder, "  Description", NormalizeMultiline(position.Description));
            AppendIfPresent(builder, "  Location", position.Location);
        }
    }

    /// <summary>
    /// Appends the prompt section for one deduplication contact and its visible interaction evidence.
    /// </summary>
    private static void AppendDeduplicationContact(StringBuilder builder, ContactEntity contact, IReadOnlyList<InteractionEntity> interactions)
    {
        builder.AppendLine($"Id: {contact.Id}");
        AppendIfPresent(builder, "Display name", contact.DisplayName);
        AppendIfPresent(builder, "Given name", contact.GivenName);
        AppendIfPresent(builder, "Family name", contact.FamilyName);
        AppendIfPresent(builder, "Primary company", contact.PrimaryCompany);
        AppendIfPresent(builder, "Primary title", contact.PrimaryTitle);
        builder.AppendLine($"Source: {contact.SourceKind} via {contact.SourceMethod}");
        AppendIfPresent(builder, "Source evidence", contact.SourceEvidence);

        string[] identities = contact.Identities
            .OrderBy(identity => identity.Type)
            .ThenByDescending(identity => identity.IsPrimary)
            .ThenBy(identity => identity.Value, StringComparer.OrdinalIgnoreCase)
            .Select(identity => $"{identity.Type}: {identity.Value}{(identity.IsPrimary ? " (primary)" : string.Empty)}")
            .ToArray();
        builder.AppendLine(identities.Length == 0
            ? "Identities: none"
            : $"Identities: {string.Join(" | ", identities)}");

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
            builder.AppendLine($"- {interaction.Type}: {ConversionHeuristics.NormalizeWhitespace(label)}");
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
}
