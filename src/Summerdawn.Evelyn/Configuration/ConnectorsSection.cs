namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the external connector configuration section.
/// </summary>
public sealed class ConnectorsSection
{
    /// <summary>
    /// Gets or sets the Microsoft connector configuration.
    /// </summary>
    public MicrosoftConnectorSection Microsoft { get; set; } = new();

    /// <summary>
    /// Gets or sets the LinkedIn connector configuration.
    /// </summary>
    public LinkedInConnectorSection LinkedIn { get; set; } = new();
}
