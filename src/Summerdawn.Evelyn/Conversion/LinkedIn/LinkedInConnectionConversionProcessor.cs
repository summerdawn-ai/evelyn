using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw LinkedIn connections into unresolved standalone identity rows.
/// </summary>
public sealed class LinkedInConnectionConversionProcessor
{
    /// <summary>
    /// Converts raw LinkedIn connections into standalone derived identities.
    /// </summary>
    /// <param name="linkedInConnections">The raw LinkedIn connections.</param>
    /// <returns>The converted standalone identity rows.</returns>
    public IReadOnlyList<ContactIdentityEntity> ConvertLinkedInConnections(IReadOnlyCollection<LinkedInConnectionRecord> linkedInConnections)
    {
        var identities = new List<ContactIdentityEntity>(linkedInConnections.Count);

        // LinkedIn connections currently seed only identities so later deduplication can attach them to contacts.
        foreach (var row in linkedInConnections)
        {
            string profileUrl = ConversionHeuristics.NormalizeWhitespace(row.ProfileUrl);
            if (profileUrl.Length == 0)
            {
                continue;
            }

            string? displayName = ConversionHeuristics.CleanLinkedInDisplayName(
                ConversionHeuristics.BestNonEmpty(row.FullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}"));

            identities.Add(
                new ContactIdentityEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    DisplayName = displayName,
                    Type = ContactIdentityType.LinkedInProfileUrl,
                    Value = profileUrl,
                    SourceCreatedUtc = ConversionHeuristics.NormalizeDateToUtcMidnight(row.ConnectedOn),
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.LinkedInConnection,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Imported from LinkedIn connection.",
                    SourceReference = SourceReferenceCodec.LinkedInConnection(profileUrl),
                });
        }

        return identities
            .OrderBy(identity => identity.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(identity => identity.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
