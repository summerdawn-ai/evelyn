namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the root configuration section for Evelyn.
/// </summary>
public sealed class EvelynSection
{
    /// <summary>
    /// Gets the default local data directory for Evelyn.
    /// </summary>
    public static string DefaultDataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai",
        "Evelyn");

    /// <summary>
    /// Gets or sets the data directory used for runtime files and databases.
    /// </summary>
    public string DataDirectory { get; set; } = DefaultDataDirectory;

    /// <summary>
    /// Gets or sets the agent configuration.
    /// </summary>
    public AgentsSection Agents { get; set; } = new();

    /// <summary>
    /// Gets or sets the connector configuration.
    /// </summary>
    public ConnectorsSection Connectors { get; set; } = new();

    /// <summary>
    /// Gets or sets the known user-identity configuration.
    /// </summary>
    public UserIdentityDefinition User { get; set; } = new();

    /// <summary>
    /// Gets or sets the pipeline worker configuration.
    /// </summary>
    public PipelineSection Pipeline { get; set; } = new();
}
