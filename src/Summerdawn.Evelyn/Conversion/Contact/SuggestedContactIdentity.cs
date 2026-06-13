using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Represents an identity that should be attached to an existing contact after a successful match.
/// </summary>
public sealed record SuggestedContactIdentity(ContactIdentityType Type, string Value, DataSourceMethod SourceMethod, DataSourceKind SourceKind, bool IsPrimary,
    double SourceConfidence, string SourceEvidence);

