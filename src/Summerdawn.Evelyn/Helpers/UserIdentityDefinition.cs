namespace Summerdawn.Evelyn;

/// <summary>
/// Represents the configured user identities that should be filtered from self-owned data.
/// </summary>
public sealed class UserIdentityDefinition
{
    /// <summary>
    /// Gets or sets the known user email addresses or simple wildcard patterns.
    /// </summary>
    public string[] EmailAddresses { get; set; } = [];

    /// <summary>
    /// Gets or sets the known user names or simple wildcard patterns.
    /// </summary>
    public string[] Names { get; set; } = [];

    /// <summary>
    /// Gets or sets the known user LinkedIn profile URLs or simple wildcard patterns.
    /// </summary>
    public string[] ProfileUrls { get; set; } = [];
}
