namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Provides access to the authenticated federation context for the current operation.
/// </summary>
public interface IFederationContextAccessor
{
    /// <summary>
    /// Gets the authenticated federation context, if one is available.
    /// </summary>
    public FederationContext? FederationContext { get; }
}
