using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents the contact chosen or created for a source person reference.
/// </summary>
public sealed record ContactResolutionResult(
    ContactEntity Contact,
    double Confidence,
    string Evidence,
    bool WasCreated);
