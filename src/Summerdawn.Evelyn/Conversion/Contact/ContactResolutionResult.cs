using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Represents the contact chosen or created for a source person reference.
/// </summary>
public sealed record ContactResolutionResult(ContactEntity Contact, double Confidence, string Evidence, bool WasCreated);

