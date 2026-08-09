using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.App.Maui.Storage;

internal sealed class MauiSecretStore : ISecretStore
{
    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => await SecureStorage.Default.GetAsync(key);

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        => SecureStorage.Default.SetAsync(key, value);

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(key);
        return Task.CompletedTask;
    }
}
