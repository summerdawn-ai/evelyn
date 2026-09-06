namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Provides the default share context for hosts that do not authenticate share callers, such as the dev harness.
/// </summary>
public sealed class UnauthenticatedShareContext : IShareContext
{
    /// <inheritdoc />
    public string? ShareId => null;
}
