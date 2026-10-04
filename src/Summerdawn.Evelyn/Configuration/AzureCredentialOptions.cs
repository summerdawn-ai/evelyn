using Azure.Identity;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents Azure Identity credential configuration.
/// </summary>
public class AzureCredentialOptions
{
    /// <summary>
    /// Gets or sets the Azure Identity credential type.
    /// </summary>
    public string CredentialType { get; set; } = nameof(DefaultAzureCredential);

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
