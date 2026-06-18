using System.Text;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Builds the contact-deduplication prompt from one unresolved identity and its visible interaction evidence.
/// </summary>
public sealed class ContactDeduplicationPromptBuilder
{
    /// <summary>
    /// Builds the full prompt for one contact-deduplication agent call.
    /// </summary>
    public string BuildPrompt(ContactDeduplicationContext context)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Unresolved identity");
        AppendIdentity(builder, context.CandidateIdentity, context.CandidateInteractions);

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Appends the prompt section for one unresolved identity and its visible interaction evidence.
    /// </summary>
    private static void AppendIdentity(StringBuilder builder, ContactIdentityEntity identity, IReadOnlyList<InteractionEntity> interactions)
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
