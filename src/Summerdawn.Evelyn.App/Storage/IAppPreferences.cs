namespace Summerdawn.Evelyn.App.Storage;

/// <summary>
/// Provides key-value storage for non-secret app state.
/// </summary>
public interface IAppPreferences
{
    /// <summary>
    /// Gets the stored string value for the specified key.
    /// </summary>
    public string? GetString(string key);

    /// <summary>
    /// Stores the specified string value.
    /// </summary>
    public void SetString(string key, string value);

    /// <summary>
    /// Removes the stored value for the specified key.
    /// </summary>
    public void Remove(string key);
}
