namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents a LinkedIn connector credential.
/// </summary>
public sealed class LinkedInCredentialDefinition
{
    /// <summary>
    /// Gets or sets the credential type, or null to use the connection default.
    /// </summary>
    public string? Type { get; set; }

    /// <summary>
    /// Gets or sets the LinkedIn access token.
    /// </summary>
    public string? AccessToken { get; set; }

    /// <summary>
    /// Validates the effective credential before use and returns it for the caller.
    /// </summary>
    internal LinkedInCredentialDefinition Validate(string path)
    {
        if (Type is not null && !string.Equals(Type, "AccessTokenCredential", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unsupported '{path}:Type' value '{Type}'.");
        }

        if (string.IsNullOrWhiteSpace(AccessToken))
        {
            throw new InvalidOperationException($"Missing '{path}:AccessToken' configuration.");
        }

        return this;
    }
}
