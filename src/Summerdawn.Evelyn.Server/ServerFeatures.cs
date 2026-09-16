namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Specifies the web surfaces included in one Server host.
/// </summary>
[Flags]
internal enum ServerFeatures
{
    /// <summary>
    /// Specifies no web surfaces.
    /// </summary>
    None = 0,

    /// <summary>
    /// Includes Evelyn's REST and agent-protocol API surfaces.
    /// </summary>
    Api = 1,

    /// <summary>
    /// Includes the Evelyn dashboard static application.
    /// </summary>
    Dashboard = 2,

    /// <summary>
    /// Includes both the API and dashboard.
    /// </summary>
    All = Api | Dashboard,
}
