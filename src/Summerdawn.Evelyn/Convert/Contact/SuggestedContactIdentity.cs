namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents an identity that should be attached to an existing contact after a successful match.
/// </summary>
public sealed record SuggestedContactIdentity(
    string Kind,
    string Value,
    string SourceKind,
    bool IsPrimary,
    double Confidence,
    string Evidence);
