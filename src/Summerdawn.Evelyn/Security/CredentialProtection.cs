using System.Security.Cryptography;
using System.Text;

using Microsoft.Identity.Client.Extensions.Msal;

using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Security;

/// <summary>
/// Protects external credential payloads with OS services or explicit unencrypted storage.
/// </summary>
public sealed class CredentialProtection(Func<string, Storage> createSecretStorage)
{
    /// <summary>
    /// Encodes a payload using the selected protection method.
    /// </summary>
    public void Write(CredentialEntity credential, byte[] payload, CredentialStorageMethod method)
    {
        credential.StorageMethod = method;
        if (method == CredentialStorageMethod.Unencrypted)
        {
            credential.Value = payload;
        }
        else if (method == CredentialStorageMethod.WindowsProtected && OperatingSystem.IsWindows())
        {
            credential.Value = ProtectedData.Protect(payload, null, DataProtectionScope.CurrentUser);
        }
        else if ((method == CredentialStorageMethod.LinuxKeyring && OperatingSystem.IsLinux())
            || (method == CredentialStorageMethod.MacKeychain && OperatingSystem.IsMacOS()))
        {
            // Keep the payload in OS-managed storage; the database stores only its lookup reference.
            // A fresh reference prevents a failed database write from overwriting the previous secret.
            string reference = Guid.NewGuid().ToString("N");
            credential.Value = Encoding.UTF8.GetBytes(reference);
            createSecretStorage(reference).WriteData(payload);
        }
        else
        {
            throw new PlatformNotSupportedException($"Credential storage method '{method}' is unavailable on this operating system.");
        }
    }

    /// <summary>
    /// Decodes a saved payload using its persisted protection method.
    /// </summary>
    public byte[] Read(CredentialEntity credential) => credential.StorageMethod switch
    {
        CredentialStorageMethod.Unencrypted => credential.Value,
        CredentialStorageMethod.WindowsProtected when OperatingSystem.IsWindows() =>
            ProtectedData.Unprotect(credential.Value, null, DataProtectionScope.CurrentUser),
        CredentialStorageMethod.LinuxKeyring when OperatingSystem.IsLinux() => ReadSecret(credential),
        CredentialStorageMethod.MacKeychain when OperatingSystem.IsMacOS() => ReadSecret(credential),
        _ => throw new PlatformNotSupportedException($"Credential storage method '{credential.StorageMethod}' is unavailable on this operating system."),
    };

    private byte[] ReadSecret(CredentialEntity credential)
    {
        byte[] payload = createSecretStorage(Encoding.UTF8.GetString(credential.Value)).ReadData();
        return payload.Length > 0 ? payload : throw new InvalidOperationException("The saved credential's OS-protected secret is missing. Sign in again.");
    }

    /// <summary>
    /// Deletes any external secret associated with the saved value.
    /// </summary>
    public void Delete(CredentialEntity credential)
    {
        if (credential.StorageMethod is CredentialStorageMethod.LinuxKeyring or CredentialStorageMethod.MacKeychain)
        {
            if ((credential.StorageMethod == CredentialStorageMethod.LinuxKeyring && !OperatingSystem.IsLinux())
                || (credential.StorageMethod == CredentialStorageMethod.MacKeychain && !OperatingSystem.IsMacOS()))
            {
                throw new PlatformNotSupportedException($"Credential storage method '{credential.StorageMethod}' is unavailable on this operating system.");
            }

            createSecretStorage(Encoding.UTF8.GetString(credential.Value)).Clear(ignoreExceptions: false);
        }
    }

    /// <summary>
    /// Selects explicit unencrypted storage or the current operating system's protection.
    /// </summary>
    public static CredentialStorageMethod SelectMethod(bool unencrypted) => unencrypted ? CredentialStorageMethod.Unencrypted
        : OperatingSystem.IsWindows() ? CredentialStorageMethod.WindowsProtected
        : OperatingSystem.IsLinux() ? CredentialStorageMethod.LinuxKeyring
        : OperatingSystem.IsMacOS() ? CredentialStorageMethod.MacKeychain
        : throw new PlatformNotSupportedException("OS-protected credential storage is unavailable. Use explicit unencrypted login if appropriate.");
}
