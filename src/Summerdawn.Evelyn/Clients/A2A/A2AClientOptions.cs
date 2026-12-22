using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents the default endpoint and authentication options for the A2A client.
/// </summary>
public sealed class A2AClientOptions
{
    /// <summary>
    /// Gets or sets the exact A2A endpoint URL.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// Gets or sets the credential for the remote endpoint.
    /// </summary>
    public CredentialDefinition Credential { get; set; } = new();
}
