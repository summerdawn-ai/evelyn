namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the root configuration shape for Evelyn.
/// </summary>
public class EvelynOptions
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
    public AgentOptions Agents { get; set; } = new();

    /// <summary>
    /// Gets or sets the connector configuration.
    /// </summary>
    public ConnectorsOptions Connectors { get; set; } = new();

    /// <summary>
    /// Gets or sets the known user-identity configuration.
    /// </summary>
    public UserOptions User { get; set; } = new();

    /// <summary>
    /// Gets or sets the refinement configuration.
    /// </summary>
    public RefinementServiceOptions Refinement { get; set; } = new();

    /// <summary>
    /// Gets or sets the configured remote Evelyn A2A destination.
    /// </summary>
    public RemoteOptions Remote { get; set; } = new();
}
