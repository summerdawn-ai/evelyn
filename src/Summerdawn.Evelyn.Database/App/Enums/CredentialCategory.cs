namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Specifies the category of the configured credential owner.
/// </summary>
public enum CredentialCategory
{
    /// <summary>
    /// Specifies a connector credential.
    /// </summary>
    Connector,

    /// <summary>
    /// Specifies a model provider credential.
    /// </summary>
    Provider,

    /// <summary>
    /// Specifies an installation identifier shared by the configured providers.
    /// </summary>
    Host,
}
