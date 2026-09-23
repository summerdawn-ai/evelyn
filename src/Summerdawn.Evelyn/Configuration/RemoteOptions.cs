namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the configured remote Evelyn A2A destination.
/// </summary>
public sealed class RemoteOptions
{
    /// <summary>
    /// Gets or sets the exact A2A endpoint URL.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// Gets or sets authentication for the remote endpoint.
    /// </summary>
    public AuthenticationOptions Authentication { get; set; } = new();
}
