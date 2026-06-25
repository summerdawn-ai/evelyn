using System.Globalization;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

using static Summerdawn.Evelyn.StringHelper;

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
            string profileUrl = NormalizeWhitespace(row.ProfileUrl);
            if (profileUrl.Length == 0)
            {
                continue;
            }

            string? displayName = row.FullName;

            identities.Add(
                new ContactIdentityEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    DisplayName = displayName,
                    Type = ContactIdentityType.LinkedInProfileUrl,
                    Value = profileUrl,
                    SourceCreatedUtc = BuildUtcMidnightTimestamp(row.ConnectedOn),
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

    /// <summary>
    /// Converts a LinkedIn connection date into a UTC-midnight timestamp string.
    /// </summary>
    private static string? BuildUtcMidnightTimestamp(string? connectedOn) =>
        string.IsNullOrWhiteSpace(connectedOn)
            ? null
            : DateOnly.Parse(connectedOn, CultureInfo.InvariantCulture)
            .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            .ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
