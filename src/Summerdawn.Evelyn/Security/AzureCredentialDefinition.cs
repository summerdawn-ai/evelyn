namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Represents an Azure Identity credential for Microsoft Graph or Foundry.
/// </summary>
public sealed class AzureCredentialDefinition
{
    /// <summary>
    /// Gets or sets the credential type, or null to use the connection default.
    /// </summary>
    public string? Type { get; set; }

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
}
