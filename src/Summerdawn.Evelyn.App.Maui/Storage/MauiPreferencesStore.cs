using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.App.Maui.Storage;

internal sealed class MauiPreferencesStore : IAppPreferences
{
    public string? GetString(string key) => Preferences.Default.ContainsKey(key) ? Preferences.Default.Get(key, string.Empty) : null;

    public void SetString(string key, string value) => Preferences.Default.Set(key, value);

    public void Remove(string key) => Preferences.Default.Remove(key);
}
