using Azure.Core;
using Azure.Identity;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Creates Azure Identity credentials from typed configuration options.
/// </summary>
internal static class AzureCredentialOptionsExtensions
{
    /// <summary>
    /// Creates the credential selected by the configured credential type.
    /// </summary>
    /// <remarks>
    /// <c>TenantId</c>, <c>ClientId</c>, and <c>ClientSecret</c> are read only from the supplied credential subsection.
    /// The supported types are <see cref="DefaultAzureCredential"/>, <see cref="ManagedIdentityCredential"/>,
    /// <see cref="AzureCliCredential"/>, and <see cref="ClientSecretCredential"/>.
    /// </remarks>
    /// <param name="options">The credential configuration.</param>
    /// <returns>The configured Azure Identity credential.</returns>
    internal static TokenCredential CreateCredential(this AzureCredentialOptions options)
    {
        if (string.Equals(options.CredentialType, nameof(DefaultAzureCredential), StringComparison.OrdinalIgnoreCase))
        {
            return new DefaultAzureCredential(new DefaultAzureCredentialOptions
            {
                TenantId = options.TenantId,
                ManagedIdentityClientId = options.ClientId,
            });
        }
        if (string.Equals(options.CredentialType, nameof(ManagedIdentityCredential), StringComparison.OrdinalIgnoreCase))
        {
            return new ManagedIdentityCredential(new ManagedIdentityCredentialOptions());
        }
        if (string.Equals(options.CredentialType, nameof(AzureCliCredential), StringComparison.OrdinalIgnoreCase))
        {
            return new AzureCliCredential(new AzureCliCredentialOptions { TenantId = options.TenantId });
        }
        if (string.Equals(options.CredentialType, nameof(ClientSecretCredential), StringComparison.OrdinalIgnoreCase))
        {
            return new ClientSecretCredential(options.TenantId!, options.ClientId!, options.ClientSecret!);
        }

        throw new ArgumentException($"Unsupported credential type '{options.CredentialType}'.", nameof(options));
    }
}
