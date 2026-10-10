namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Specifies the format of a saved credential's unprotected payload.
/// </summary>
public enum CredentialValueType
{
    /// <summary>
    /// Specifies MSAL's serialized token-cache document.
    /// </summary>
    MsalCache,
}
