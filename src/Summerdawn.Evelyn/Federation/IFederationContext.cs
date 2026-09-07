namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Exposes the federation grant identity that the HTTP layer authenticated for the current request.
/// </summary>
/// <remarks>
/// Federation tools read the caller identity from this context instead of from prompt text, so an external
/// caller cannot claim another grant by asking the agent for it.
/// </remarks>
public interface IFederationContext
{
    /// <summary>
    /// Gets the identifier of the federation grant that the current request was authenticated for, or <see langword="null"/> outside a federation request.
    /// </summary>
    public string? FederationGrantId { get; }
}
