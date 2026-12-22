using Azure.Core;
using Azure.Identity;

using Microsoft.Identity.Client;

using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Manages explicit Microsoft Graph login, database-backed persistence, and silent token acquisition.
/// </summary>
/// <remarks>
/// Each connector has one saved account. Ordinary requests never initiate interactive login.
/// The configured mailbox remains independent of that account; Graph authorizes access to it.
/// </remarks>
public sealed class MicrosoftGraphAuthenticationSession(IPublicClientApplication application, CredentialStore store, CredentialProtection protection,
    SystemWebViewOptions browserOptions, ILogger<MicrosoftGraphAuthenticationSession> logger) : IDisposable
{
    private static readonly string[] GraphScopes =
    [
        "https://graph.microsoft.com/User.Read",
        "https://graph.microsoft.com/Contacts.Read",
        "https://graph.microsoft.com/Mail.Read",
        "https://graph.microsoft.com/Calendars.Read",
    ];

    private readonly SemaphoreSlim sessionGate = new(1, 1);
    private byte[]? cachePayload;

    private void LoadCache(byte[]? payload)
    {
        cachePayload = payload;
        // MSAL exposes serialization through notifications; the session gate and database transaction span all notifications.
        application.UserTokenCache.SetBeforeAccess(args => args.TokenCache.DeserializeMsalV3(cachePayload, shouldClearExistingCache: true));
        application.UserTokenCache.SetAfterAccess(args =>
        {
            if (args.HasStateChanged)
            {
                cachePayload = args.TokenCache.SerializeMsalV3();
            }
        });
    }

    /// <summary>
    /// Signs in through device code and saves the new session only after authentication succeeds.
    /// </summary>
    public Task LoginAsync(Func<DeviceCodeResult, Task> deviceCodeCallback, bool unencrypted = false, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(() => application.AcquireTokenWithDeviceCode(GraphScopes, deviceCodeCallback).ExecuteAsync(cancellationToken), unencrypted,
            cancellationToken);

    /// <summary>
    /// Signs in through the system browser and a localhost callback.
    /// </summary>
    public Task LoginBrowserAsync(bool unencrypted = false, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(() => application.AcquireTokenInteractive(GraphScopes)
            .WithUseEmbeddedWebView(false)
            .WithSystemWebViewOptions(browserOptions)
            .WithPrompt(Prompt.SelectAccount)
            .ExecuteAsync(cancellationToken), unencrypted, cancellationToken);

    private async Task LoginCoreAsync(Func<Task<AuthenticationResult>> authenticate, bool unencrypted, CancellationToken cancellationToken)
    {
        await sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        CredentialEntity? replacement = null;
        bool committed = false;
        try
        {
            // Authenticate independently of the saved cache, leaving the previous database session intact on failure.
            LoadCache(null);
            logger.LogInformation("Starting Microsoft Graph login.");
            var result = await authenticate().ConfigureAwait(false);
            foreach (var account in await application.GetAccountsAsync().ConfigureAwait(false))
            {
                if (account.HomeAccountId.Identifier != result.Account.HomeAccountId.Identifier)
                {
                    await application.RemoveAsync(account).ConfigureAwait(false);
                }
            }

            // Verify the silent path before replacing the persisted login.
            await application.AcquireTokenSilent(GraphScopes, result.Account).ExecuteAsync(cancellationToken).ConfigureAwait(false);
            replacement = CreateCredential();
            protection.Write(replacement, cachePayload!, CredentialProtection.SelectMethod(unencrypted));
            var previous = await store.ExecuteAsync(CredentialCategory.Connector, "Microsoft", CredentialValueType.MsalCache, (context, existing) =>
            {
                if (existing is not null)
                {
                    replacement.Id = existing.Id;
                    context.Credentials.Update(replacement);
                }
                else
                {
                    context.Credentials.Add(replacement);
                }
                return Task.FromResult(existing);
            }, cancellationToken).ConfigureAwait(false);
            committed = true;
            DeletePreviousSecret(previous);
            logger.LogInformation("Saved Microsoft Graph login as {AccountName} using {StorageMethod} storage.",
                result.Account.Username, replacement.StorageMethod);
        }
        finally
        {
            if (!committed && replacement is not null)
            {
                DeletePreviousSecret(replacement);
            }
            sessionGate.Release();
        }
    }

    /// <summary>
    /// Removes the connector's local saved session without revoking Microsoft consent.
    /// </summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await store.ExecuteAsync(CredentialCategory.Connector, "Microsoft", CredentialValueType.MsalCache, (context, existing) =>
            {
                if (existing is not null)
                {
                    // Delete the secret first to avoid orphaning it. Retrying logout is safe if the secret is already gone.
                    protection.Delete(existing);
                    context.Credentials.Remove(existing);
                }
                return Task.FromResult(true);
            }, cancellationToken).ConfigureAwait(false);
            LoadCache(null);
            logger.LogInformation("Removed the local Microsoft Graph login.");
        }
        finally
        {
            sessionGate.Release();
        }
    }

    /// <summary>
    /// Acquires a Graph token silently and persists any refresh changes using the saved storage method.
    /// </summary>
    public async Task<AccessToken> AcquireTokenAsync(CancellationToken cancellationToken = default)
    {
        await sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        CredentialEntity? written = null;
        bool committed = false;
        try
        {
            var acquired = await store.ExecuteAsync(CredentialCategory.Connector, "Microsoft", CredentialValueType.MsalCache, async (context, existing) =>
            {
                if (existing is null)
                {
                    throw LoginRequired();
                }
                byte[] original = protection.Read(existing);
                LoadCache(original);
                var accounts = (await application.GetAccountsAsync().ConfigureAwait(false)).ToArray();
                if (accounts.Length != 1)
                {
                    throw LoginRequired();
                }

                var result = await application.AcquireTokenSilent(GraphScopes, accounts[0]).ExecuteAsync(cancellationToken).ConfigureAwait(false);
                byte[] updated = cachePayload!;
                CredentialEntity? previous = null;
                if (!updated.AsSpan().SequenceEqual(original))
                {
                    written = CreateCredential();
                    protection.Write(written, updated, existing.StorageMethod);
                    previous = existing;
                    written.Id = existing.Id;
                    context.Credentials.Update(written);
                }
                return (Token: new AccessToken(result.AccessToken, result.ExpiresOn), Previous: previous);
            }, cancellationToken).ConfigureAwait(false);
            committed = true;
            DeletePreviousSecret(acquired.Previous);
            return acquired.Token;
        }
        catch (MsalUiRequiredException exception)
        {
            throw LoginRequired(exception);
        }
        finally
        {
            if (!committed && written is not null)
            {
                DeletePreviousSecret(written);
            }
            sessionGate.Release();
        }
    }

    private static CredentialEntity CreateCredential() => new()
    {
        Id = Guid.NewGuid().ToString(),
        Category = CredentialCategory.Connector,
        Key = "Microsoft",
        Type = CredentialValueType.MsalCache,
        Value = [],
    };

    private void DeletePreviousSecret(CredentialEntity? previous)
    {
        if (previous is null)
        {
            return;
        }
        try
        {
            protection.Delete(previous);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not remove an unused OS-protected Microsoft secret because {FailureReason}.", exception.Message);
        }
    }

    private static AuthenticationFailedException LoginRequired(Exception? innerException = null) =>
        new("Microsoft Graph login is required. Run 'evelyn login connector Microsoft' with the same settings.", innerException);

    /// <inheritdoc />
    public void Dispose()
    {
        application.UserTokenCache.SetBeforeAccess(null);
        application.UserTokenCache.SetAfterAccess(null);
        sessionGate.Dispose();
    }
}
