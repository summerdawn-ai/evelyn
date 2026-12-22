namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents the credential supplied to an outgoing connection.
/// </summary>
public sealed class CredentialDefinition
{
    /// <summary>
    /// Gets or sets the credential type, or null to use the connection default.
    /// </summary>
    public string? Type { get; set; }

    /// <summary>
    /// Gets or sets the API key for a model provider or remote endpoint.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the LinkedIn access token.
    /// </summary>
    public string? AccessToken { get; set; }

    /// <summary>
    /// Gets or sets the Microsoft Entra tenant identifier.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// Gets or sets the application client identifier.
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// Gets or sets the application client secret.
    /// </summary>
    public string? ClientSecret { get; set; }

    /// <summary>
    /// Resolves the API key for a model or remote endpoint. Only explicit None permits anonymous requests.
    /// </summary>
    internal string? GetApiKey()
    {
        if (string.Equals(Type, "None", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (Type is not null && !string.Equals(Type, "ApiKeyCredential", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unsupported API key credential type '{Type}'.");
        }

        return !string.IsNullOrWhiteSpace(ApiKey) ? ApiKey : throw new InvalidOperationException("Missing Credential:ApiKey configuration.");
    }
}
