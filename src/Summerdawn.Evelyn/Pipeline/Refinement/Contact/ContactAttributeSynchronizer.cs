using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Synchronizes the contact attributes owned by one agent.
/// </summary>
internal static class ContactAttributeSynchronizer
{
    /// <summary>
    /// Updates matching attributes in place and removes obsolete rows for the same source.
    /// </summary>
    public static void Apply(EvelynDerivedDbContext db, ContactEntity contact, IReadOnlyList<ContactEnrichmentAttribute> attributes, DataSourceKind source)
    {
        var existing = contact.Attributes
            .Where(attribute => attribute.SourceKind == source)
            .OrderBy(attribute => attribute.CreatedUtc)
            .ToLookup(attribute => Key(attribute.Type, attribute.Relation, attribute.Value), StringComparer.OrdinalIgnoreCase);
        var retained = new HashSet<string>();
        foreach (var desired in attributes)
        {
            var match = existing[Key(desired.Type, desired.Relation, desired.Value)].FirstOrDefault();
            if (match is null)
            {
                db.ContactAttributes.Add(new ContactAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = contact.Id,
                    Type = desired.Type,
                    Value = desired.Value,
                    Relation = desired.Relation,
                    Stability = desired.Stability,
                    SourceKind = source,
                    SourceMethod = DataSourceMethod.Llm,
                    SourceConfidence = desired.Confidence,
                    SourceEvidence = desired.Evidence,
                });
                continue;
            }

            retained.Add(match.Id);
            match.Type = desired.Type;
            match.Value = desired.Value;
            match.Relation = desired.Relation;
            match.Stability = desired.Stability;
            match.SourceMethod = DataSourceMethod.Llm;

            // An unchanged fact may outlive its original evidence. Never attach the old score to a new basis.
            bool newEvidence = desired.Evidence is not null && desired.Evidence != match.SourceEvidence;
            match.SourceEvidence = desired.Evidence ?? match.SourceEvidence;
            match.SourceConfidence = newEvidence ? desired.Confidence : desired.Confidence ?? match.SourceConfidence;
        }

        db.ContactAttributes.RemoveRange(existing.SelectMany(group => group).Where(row => !retained.Contains(row.Id)));
    }

    /// <summary>
    /// Builds the normalized identity used to match attributes independently of stability.
    /// </summary>
    internal static string Key(AttributeType type, string? relation, string value) =>
        $"{type}|{NormalizeWhitespace(relation)}|{NormalizeWhitespace(value)}";
}
