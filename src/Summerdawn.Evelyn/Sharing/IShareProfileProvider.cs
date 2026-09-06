namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Resolves approved sharing profiles from the management database.
/// </summary>
public interface IShareProfileProvider
{
    /// <summary>
    /// Loads the sharing profile of the caller that the current request was authenticated for.
    /// </summary>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The approved profile, or <see langword="null"/> when the request has no authenticated share.</returns>
    public Task<ShareProfile?> GetCurrentProfileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the sharing profile that the specified API key identifies.
    /// </summary>
    /// <param name="apiKey">The API key presented by the external caller.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The approved profile, or <see langword="null"/> when no share matches the key.</returns>
    public Task<ShareProfile?> GetProfileByApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);
}
