namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Provides the default federation context for hosts that do not authenticate federation callers, such as the dev harness.
/// </summary>
public sealed class UnauthenticatedFederationContext : IFederationContext
{
    /// <inheritdoc />
    public string? FederationGrantId => null;
}
