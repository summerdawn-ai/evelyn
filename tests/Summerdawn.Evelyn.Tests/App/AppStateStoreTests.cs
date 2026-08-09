using Summerdawn.Evelyn.App.Models;
using Summerdawn.Evelyn.App.Services;
using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.Tests.App;

public sealed class AppStateStoreTests
{
    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsConnectionAndMessages()
    {
        var preferences = new InMemoryPreferences();
        var secrets = new InMemorySecretStore();
        var store = new AppStateStore(preferences, secrets);
        var snapshot = new AppSessionSnapshot(
            new ConnectionSettings("http://10.0.2.2:5000/", "demo-key"),
            "conversation-123",
            [
                new ChatMessage { Text = "Hi", IsUser = true, CreatedAtUtc = DateTimeOffset.Parse("2026-07-05T18:00:00Z") },
                new ChatMessage { Text = "Hello", IsUser = false, CreatedAtUtc = DateTimeOffset.Parse("2026-07-05T18:00:01Z") },
            ]);

        await store.SaveAsync(snapshot);
        var reloaded = await store.LoadAsync();

        Assert.NotNull(reloaded.ConnectionSettings);
        Assert.Equal(snapshot.ConnectionSettings, reloaded.ConnectionSettings);
        Assert.Equal("conversation-123", reloaded.ConversationId);
        Assert.Collection(
            reloaded.Messages,
            message =>
            {
                Assert.True(message.IsUser);
                Assert.Equal("Hi", message.Text);
            },
            message =>
            {
                Assert.False(message.IsUser);
                Assert.Equal("Hello", message.Text);
            });
    }

    [Fact]
    public async Task SaveAsync_WithNullConnection_ClearsPersistedValues()
    {
        var preferences = new InMemoryPreferences();
        var secrets = new InMemorySecretStore();
        var store = new AppStateStore(preferences, secrets);

        await store.SaveAsync(new AppSessionSnapshot(new ConnectionSettings("http://10.0.2.2:5000/", "demo-key"), null, []));
        await store.SaveAsync(new AppSessionSnapshot(null, null, []));
        var reloaded = await store.LoadAsync();

        Assert.Null(reloaded.ConnectionSettings);
        Assert.Empty(reloaded.Messages);
        Assert.Null(preferences.GetString("summerdawn.evelyn.app.base-url"));
        Assert.Null(await secrets.GetAsync("summerdawn.evelyn.app.api-key"));
    }

    private sealed class InMemoryPreferences : IAppPreferences
    {
        private readonly Dictionary<string, string> values = [];

        public string? GetString(string key) => values.TryGetValue(key, out string? value) ? value : null;

        public void SetString(string key, string value) => values[key] = value;

        public void Remove(string key) => values.Remove(key);
    }

    private sealed class InMemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> values = [];

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(values.TryGetValue(key, out string? value) ? value : null);

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
