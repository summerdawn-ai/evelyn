namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the resolved storage configuration for a Microsoft delegated login.
/// </summary>
public sealed class MicrosoftAuthenticationOptions
{
    /// <summary>
    /// Gets or sets the configured Microsoft mailbox address.
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the directory for the protected token cache and account binding.
    /// </summary>
    public string CacheDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the cache name isolating this application's configured mailbox.
    /// </summary>
    public string CacheName { get; set; } = string.Empty;
}
