namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Resolves approved federation grants from the application database.
/// </summary>
public interface IFederationGrantProvider
{
    /// <summary>
    /// Loads the federation grant of the caller that the current request was authenticated for.
    /// </summary>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The approved grant, or <see langword="null"/> when the request has no authenticated federation grant.</returns>
    public Task<FederationGrant?> GetCurrentGrantAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the federation grant that the specified API key identifies.
    /// </summary>
    /// <param name="apiKey">The API key presented by the external caller.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The approved grant, or <see langword="null"/> when no grant matches the key.</returns>
    public Task<FederationGrant?> GetGrantByApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);
}
