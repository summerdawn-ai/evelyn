namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents the authenticated federation caller for the current operation.
/// </summary>
/// <param name="FederationGrantId">The identifier of the federation grant that authenticated the caller.</param>
public sealed record FederationContext(string FederationGrantId);
