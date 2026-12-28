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

    /// <summary>
    /// Specifies a LinkedIn access token, local account and expiry.
    /// </summary>
    LinkedInAccessToken,

    /// <summary>
    /// Specifies a ChatGPT registration and its optional OAuth tokens.
    /// </summary>
    ChatGptSession,

    /// <summary>
    /// Specifies the non-secret ChatGPT host identifier shared by this installation.
    /// </summary>
    ChatGptHostId,
}
