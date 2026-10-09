using Azure.Core;
using Azure.Identity;

using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Manages explicit Microsoft browser and device-code login, protected persistence, and silent token acquisition.
/// </summary>
/// <remarks>
/// Browser or device-code login establishes the session and persists its selected account and protected token cache.
/// Token requests acquire tokens silently for that account, using cached tokens or refreshing them through MSAL.
/// When interactive authentication is required, token acquisition fails with a login-required error rather than opening a browser or starting device-code login.
/// </remarks>
public sealed class MicrosoftAuthenticationSession(IPublicClientApplication application, IOptions<MicrosoftAuthenticationOptions> options,
    Func<Task<MsalCacheHelper>> createCache, SystemWebViewOptions browserOptions, ILogger<MicrosoftAuthenticationSession> logger) : IDisposable
{
    private static readonly string[] GraphScopes =
    [
        "https://graph.microsoft.com/User.Read",
        "https://graph.microsoft.com/Contacts.Read",
        "https://graph.microsoft.com/Mail.Read",
        "https://graph.microsoft.com/Calendars.Read",
    ];

    private readonly SemaphoreSlim cacheInitialization = new(1, 1);
    private MsalCacheHelper? cacheHelper;

    private string BindingPath => Path.Combine(options.Value.CacheDirectory, $"{options.Value.CacheName}.account");

    /// <summary>
    /// Signs in through device code, binds the selected account, and verifies silent token acquisition.
    /// </summary>
    public async Task LoginAsync(Func<DeviceCodeResult, Task> deviceCodeCallback, CancellationToken cancellationToken = default)
    {
        await InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Starting Microsoft device-code login for configured mailbox {UserId}.", options.Value.UserId);

        var result = await application.AcquireTokenWithDeviceCode(GraphScopes, deviceCodeCallback).ExecuteAsync(cancellationToken).ConfigureAwait(false);
        await CompleteLoginAsync(result, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Signs in through the system browser and a localhost callback, then binds and verifies the selected account.
    /// </summary>
    public async Task LoginBrowserAsync(CancellationToken cancellationToken = default)
    {
        await InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Starting Microsoft browser login for configured mailbox {UserId} with a localhost callback.", options.Value.UserId);

        var result = await application.AcquireTokenInteractive(GraphScopes)
            .WithUseEmbeddedWebView(false)
            .WithSystemWebViewOptions(browserOptions)
            .WithPrompt(Prompt.SelectAccount)
            .ExecuteAsync(cancellationToken).ConfigureAwait(false);
        await CompleteLoginAsync(result, cancellationToken).ConfigureAwait(false);
    }

    private async Task CompleteLoginAsync(AuthenticationResult result, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(BindingPath, result.Account.HomeAccountId.Identifier, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Signed in to Microsoft as {AccountName} for configured mailbox {UserId} with scopes {Scopes} and a token expiring at {ExpiresOn}.",
            result.Account.Username, options.Value.UserId, string.Join(", ", result.Scopes), result.ExpiresOn);

        // Reacquire from the bound account so a successful login also proves the non-interactive credential path works.
        var silentResult = await AcquireTokenAsync(cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Verified silent Microsoft token acquisition for mailbox {UserId} with a token expiring at {ExpiresOn}.",
            options.Value.UserId, silentResult.ExpiresOn);
    }

    /// <summary>
    /// Removes the locally cached accounts and binding without revoking Microsoft-wide consent.
    /// </summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // The cache is isolated by app, authority, and mailbox; the data directory does not determine the local login.
        foreach (var account in await application.GetAccountsAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await application.RemoveAsync(account).ConfigureAwait(false);
        }

        File.Delete(BindingPath);
        logger.LogInformation("Removed the local Microsoft login for configured mailbox {UserId}.", options.Value.UserId);
    }

    /// <summary>
    /// Acquires a Graph token silently for the explicitly bound account.
    /// </summary>
    public async Task<AccessToken> AcquireTokenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(BindingPath))
        {
            throw LoginRequired();
        }

        string homeAccountId = await File.ReadAllTextAsync(BindingPath, cancellationToken).ConfigureAwait(false);
        await InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await application.GetAccountsAsync().ConfigureAwait(false);
        var account = accounts.SingleOrDefault(candidate => candidate.HomeAccountId.Identifier == homeAccountId);
        if (account is null)
        {
            throw LoginRequired();
        }

        try
        {
            var result = await application.AcquireTokenSilent(GraphScopes, account).ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return new AccessToken(result.AccessToken, result.ExpiresOn);
        }
        catch (MsalUiRequiredException exception)
        {
            throw LoginRequired(exception);
        }
    }

    private async Task InitializeCacheAsync(CancellationToken cancellationToken)
    {
        await cacheInitialization.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (cacheHelper is not null)
            {
                return;
            }

            var helper = await createCache().ConfigureAwait(false);
            // Fail explicitly if OS-protected persistence is unavailable; never enable the plaintext fallback.
            helper.VerifyPersistence();
            helper.RegisterCache(application.UserTokenCache);
            cacheHelper = helper;
        }
        finally
        {
            cacheInitialization.Release();
        }
    }

    private AuthenticationFailedException LoginRequired(Exception? innerException = null) =>
        new($"Microsoft login is required for mailbox '{options.Value.UserId}'. Run 'evelyn login connector Microsoft' with the same settings.", innerException);

    /// <inheritdoc />
    public void Dispose()
    {
        cacheHelper?.UnregisterCache(application.UserTokenCache);
        cacheInitialization.Dispose();
    }
}
