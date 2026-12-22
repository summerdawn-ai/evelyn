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

    internal bool IsInteractive => Type is null || string.Equals(Type, "InteractiveLoginCredential", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Validates the selected credential before connecting to LinkedIn.
    /// </summary>
    internal void Validate()
    {
        const string path = "Evelyn:Connectors:LinkedIn:Credential";
        if (IsInteractive)
        {
            return;
        }
        if (!string.Equals(Type, "AccessTokenCredential", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unsupported '{path}:Type' value '{Type}'.");
        }
        if (string.IsNullOrWhiteSpace(AccessToken))
        {
            throw new InvalidOperationException($"Missing '{path}:AccessToken' configuration.");
        }
    }
}
