namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents the configured authentication method for a model or remote endpoint.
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
    /// Validates the effective credential before use and returns it for the caller.
    /// </summary>
    internal CredentialDefinition Validate(string path)
    {
        if (string.Equals(Type, "None", StringComparison.OrdinalIgnoreCase))
        {
            return this;
        }

        if (Type is not null && !string.Equals(Type, "ApiKeyCredential", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unsupported '{path}:Type' value '{Type}'.");
        }

        if (string.IsNullOrWhiteSpace(ApiKey))
        {
            throw new InvalidOperationException($"Missing '{path}:ApiKey' configuration.");
        }

        return this;
    }
}
