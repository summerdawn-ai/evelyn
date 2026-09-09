namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Represents the administrator input used to create a federation grant.
/// </summary>
/// <param name="Name">The friendly name of the external caller.</param>
/// <param name="PolicyText">The policy that governs the caller's access.</param>
public sealed record CreateFederationGrantRequest(string Name, string PolicyText);
