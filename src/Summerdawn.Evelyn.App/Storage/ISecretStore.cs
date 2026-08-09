namespace Summerdawn.Evelyn.App.Storage;

/// <summary>
/// Provides storage for secrets such as API keys.
/// </summary>
public interface ISecretStore
{
    /// <summary>
    /// Gets the secret value for the specified key.
    /// </summary>
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the secret value for the specified key.
    /// </summary>
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes the secret stored for the specified key.
    /// </summary>
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}
