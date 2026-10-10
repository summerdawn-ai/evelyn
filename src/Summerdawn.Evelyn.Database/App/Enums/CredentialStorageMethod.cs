namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Specifies the protection method for a saved credential value.
/// </summary>
public enum CredentialStorageMethod
{
    /// <summary>
    /// Specifies unencrypted bytes stored in the application database.
    /// </summary>
    Unencrypted,

    /// <summary>
    /// Specifies bytes protected for the current Windows user.
    /// </summary>
    WindowsProtected,

    /// <summary>
    /// Specifies a reference to a Linux keyring secret.
    /// </summary>
    LinuxKeyring,

    /// <summary>
    /// Specifies a reference to a macOS keychain secret.
    /// </summary>
    MacKeychain,
}
