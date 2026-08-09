using System.Text.Json;

using Summerdawn.Evelyn.App.Models;
using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.App.Services;

/// <summary>
/// Loads and saves the persisted app session state across launches.
/// </summary>
public sealed class AppStateStore(IAppPreferences preferences, ISecretStore secretStore)
{
    private const string BaseUrlKey = "summerdawn.evelyn.app.base-url";
    private const string ApiKeyKey = "summerdawn.evelyn.app.api-key";
    private const string SessionStateKey = "summerdawn.evelyn.app.session-state";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Loads the persisted app session snapshot.
    /// </summary>
    public async Task<AppSessionSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        string? baseUrl = preferences.GetString(BaseUrlKey);
        string? payload = preferences.GetString(SessionStateKey);
        string? apiKey = await secretStore.GetAsync(ApiKeyKey, cancellationToken);

        var state = default(StoredSessionState);
        if (!string.IsNullOrWhiteSpace(payload))
        {
            state = JsonSerializer.Deserialize<StoredSessionState>(payload, JsonOptions);
        }

        var connectionSettings = string.IsNullOrWhiteSpace(baseUrl) ? null : new ConnectionSettings(baseUrl, apiKey);
        var messages = (IReadOnlyList<ChatMessage>)(state?.Messages ?? []);
        return new AppSessionSnapshot(connectionSettings, state?.ConversationId, messages);
    }

    /// <summary>
    /// Saves the current app session snapshot.
    /// </summary>
    public async Task SaveAsync(AppSessionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (snapshot.ConnectionSettings is null)
        {
            preferences.Remove(BaseUrlKey);
            await secretStore.RemoveAsync(ApiKeyKey, cancellationToken);
        }
        else
        {
            preferences.SetString(BaseUrlKey, snapshot.ConnectionSettings.BaseUrl);
            if (string.IsNullOrWhiteSpace(snapshot.ConnectionSettings.ApiKey))
            {
                await secretStore.RemoveAsync(ApiKeyKey, cancellationToken);
            }
            else
            {
                await secretStore.SetAsync(ApiKeyKey, snapshot.ConnectionSettings.ApiKey, cancellationToken);
            }
        }

        var storedState = new StoredSessionState
        {
            ConversationId = snapshot.ConversationId,
            Messages = snapshot.Messages.ToList(),
        };
        preferences.SetString(SessionStateKey, JsonSerializer.Serialize(storedState, JsonOptions));
    }

    private sealed class StoredSessionState
    {
        public string? ConversationId { get; set; }

        public List<ChatMessage> Messages { get; set; } = [];
    }
}
