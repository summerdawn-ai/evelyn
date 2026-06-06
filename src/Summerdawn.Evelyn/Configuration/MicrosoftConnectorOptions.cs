namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents configuration options for Microsoft connectors.
/// </summary>
public class MicrosoftConnectorOptions
{
    /// <summary>
    /// Gets or sets the Azure tenant identifier.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// Gets or sets the Microsoft account user identifier.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Gets or sets the application client identifier.
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// Gets or sets the application client secret.
    /// </summary>
    public string? ClientSecret { get; set; }
}
