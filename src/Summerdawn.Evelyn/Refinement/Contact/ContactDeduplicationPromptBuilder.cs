using System.Text;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds the contact-deduplication prompt from one candidate and a bounded set of possible matches.
/// </summary>
public sealed class ContactDeduplicationPromptBuilder
{
    /// <summary>
    /// Builds the full prompt for one contact-deduplication agent call.
    /// </summary>
    public string BuildPrompt(ContactDeduplicationContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Candidate contact");
        AppendContact(builder, context.Candidate, context.CandidateInteractions);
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
                AppendContact(builder, match, interactions ?? []);
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Appends the prompt section for one contact and its visible interaction evidence.
    /// </summary>
    private static void AppendContact(StringBuilder builder, ContactEntity contact, IReadOnlyList<InteractionEntity> interactions)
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

        string[] attributes = contact.Attributes
            .OrderBy(attribute => attribute.Type)
            .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
            .Select(attribute => $"{attribute.Type}: {attribute.Value}")
            .Take(8)
            .ToArray();
        if (attributes.Length > 0)
        {
            builder.AppendLine($"Attributes: {string.Join(" | ", attributes)}");
        }

        string[] notes = contact.Notes
            .OrderByDescending(note => note.ObservedUtc)
            .ThenBy(note => note.Type)
            .Select(note => ConversionHeuristics.NormalizeWhitespace(note.Text))
            .Where(note => note.Length > 0)
            .Take(3)
            .ToArray();
        if (notes.Length > 0)
        {
            builder.AppendLine($"Notes: {string.Join(" || ", notes)}");
        }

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
    /// Appends a single labeled line when a value is present.
    /// </summary>
    private static void AppendIfPresent(StringBuilder builder, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.AppendLine($"{label}: {value.Trim()}");
        }
    }
}
