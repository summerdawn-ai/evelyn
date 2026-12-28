using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Signs each named provider in to ChatGPT, renews its access tokens and signs it out.
/// </summary>
public sealed class ChatGptAuthenticationSession(CredentialStore store, CredentialProtection protection, IHttpClientFactory clients,
    ILogger<ChatGptAuthenticationSession> logger)
{
    /// <summary>
    /// Specifies the OpenAI issuer that authorizes the account and issues, renews and revokes its tokens.
    /// </summary>
    internal const string Issuer = "https://auth.openai.com";

    /// <summary>
    /// Specifies the API resource for which Evelyn requests plan access.
    /// </summary>
    internal const string Resource = "https://api.openai.com/v1";

    /// <summary>
    /// Specifies the OAuth scope that grants permission to use the account's ChatGPT plan for inference.
    /// </summary>
    internal const string PlanScope = "chatgpt.tokens.use.direct";

    internal const string ResponsesEndpoint = Resource + "/responses";

    /// <summary>
    /// Signs in to ChatGPT through the system browser and a loopback callback.
    /// </summary>
    public Task LoginBrowserAsync(string providerName, bool unencrypted = false, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(providerName, unencrypted, ChatGptAuthenticationReceiver.AuthorizeAsync, cancellationToken);

    /// <summary>
    /// Verifies account identity and plan access before saving the provider's credentials.
    /// </summary>
    /// <remarks>
    /// All providers in one data directory share the host ID stored in <c>app.db</c>. Each provider name has its own
    /// credential record containing the issued client ID, the verified account subject and any active tokens.
    /// A new database starts a new registration even if the same provider name exists on another installation.
    /// </remarks>
    /// <param name="providerName">The provider name under which to save the account registration.</param>
    /// <param name="unencrypted">Whether to store the credentials directly in the database without OS protection.</param>
    /// <param name="authorize">Opens the browser and returns the client ID, verified account subject and token response.</param>
    /// <param name="cancellationToken">Cancels the sign-in attempt.</param>
    internal async Task LoginCoreAsync(string providerName, bool unencrypted,
        Func<HttpClient, string, string?, string?, CancellationToken, Task<(string Client, string Subject, JsonElement Tokens)>> authorize,
        CancellationToken cancellationToken)
    {
        var method = CredentialProtection.SelectMethod(unencrypted);
        string hostId = await GetHostIdAsync(cancellationToken);

        var saved = await ReadSessionAsync(providerName, cancellationToken);

        // Reuse this provider's issued client ID. A signed-out provider retains that ID but has no ID token to hint the account.
        using var http = clients.CreateClient(nameof(ChatGptAuthenticationSession));
        logger.LogInformation("Starting Sign in with ChatGPT for provider {ProviderName}.", providerName);
        var (client, subject, tokens) = await authorize(http, hostId, saved?.Client, saved?.Tokens?.IdToken, cancellationToken);

        // The browser may offer several accounts. Only the original account can renew this registration.
        if (saved?.Subject is not null && saved.Subject != subject)
        {
            throw new InvalidOperationException("The ChatGPT account does not match this registration.");
        }

        // Identity alone is enough to sign in to ChatGPT, but Evelyn also needs permission to run inference.
        var grant = ReadTokens(tokens)
            ?? throw new InvalidOperationException("ChatGPT plan usage was not granted. Sign in again and authorize plan access.");

        // Another process may have logged out or rotated the refresh token while the browser was open.
        // Compare against the original snapshot under the database reservation before replacing anything.
        await UpdateAsync(providerName, current =>
        {
            if (current?.Client != saved?.Client || current?.Tokens?.RefreshToken != saved?.Tokens?.RefreshToken)
            {
                throw new InvalidOperationException("The saved ChatGPT session changed during sign-in. Please try again.");
            }
            return Task.FromResult(new Session(client, subject, grant));
        }, cancellationToken, method);
        logger.LogInformation("Signed in with ChatGPT for provider {ProviderName} using {StorageMethod} storage.", providerName, method);
    }

    /// <summary>
    /// Returns a usable access token for the provider, refreshing it when it is close to expiry.
    /// </summary>
    /// <remarks>
    /// The credential store serializes renewal across processes. A server and a CLI command can share the same
    /// session, but only one of them can exchange a given refresh token. This method never opens a browser.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The provider needs a new sign-in or its token expired before renewal was allowed.</exception>
    internal async Task<string> AcquireTokenAsync(string providerName, CancellationToken cancellationToken)
    {
        string signInRequired = $"Sign in with ChatGPT for provider '{providerName}'. Run 'evelyn login provider {providerName}' with the same settings.";

        // A signed-out provider retains its registration. Only a session with tokens can serve a request.
        var snapshot = await ReadSessionAsync(providerName, cancellationToken);
        var current = snapshot?.Tokens ?? throw new InvalidOperationException(signInRequired);
        if (!NeedsRefresh(current))
        {
            return current.AccessToken;
        }

        var saved = await UpdateAsync(providerName, async session =>
        {
            // Another process may have refreshed or signed out while we waited for the writer. Recheck the current row.
            var tokens = session?.Tokens ?? throw new InvalidOperationException(signInRequired);
            if (!NeedsRefresh(tokens))
            {
                return session;
            }

            // Keep the database reservation until the replacement token is saved. A second caller must read the new token.
            using var http = clients.CreateClient(nameof(ChatGptAuthenticationSession));
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = session.Client,
                ["refresh_token"] = tokens.RefreshToken,
                ["resource"] = Resource
            });
            // PostAsync buffers the response. Once dispatched, rotation must finish even if the caller cancels.
            // Bound the exchange while we hold the SQLite writer.
            cancellationToken.ThrowIfCancellationRequested();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await http.PostAsync($"{Issuer}/api/accounts/oauth/token", form, timeout.Token);

            // A server outage can return a non-JSON body. Leave the current session intact so a later request can retry.
            if ((int)response.StatusCode >= 500)
            {
                response.EnsureSuccessStatusCode();
            }

            var body = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken.None);
            if (!response.IsSuccessStatusCode && body.TryGetProperty("error", out var error))
            {
                // Only discard credentials when OpenAI says this refresh token can no longer be used.
                // Other errors propagate out of the transaction without changing the saved session.
                string? code = error.ValueKind == JsonValueKind.String ? error.GetString() : error.GetProperty("code").GetString();
                if (code is "invalid_grant" or "invalid_refresh_token" or "token_expired" or "refresh_token_expired"
                    or "refresh_token_invalidated" or "refresh_token_reused")
                {
                    return session with { Tokens = null };
                }
            }
            response.EnsureSuccessStatusCode();
            var replacement = ReadTokens(body, tokens);
            return session with { Tokens = replacement };
        }, cancellationToken);

        // Report cancellation or a lost grant only after the transaction commits.
        cancellationToken.ThrowIfCancellationRequested();
        return saved.Tokens?.AccessToken ?? throw new InvalidOperationException(signInRequired);
    }

    /// <summary>
    /// Checks whether the token is within two minutes of expiry and OpenAI allows renewal.
    /// </summary>
    private static bool NeedsRefresh(Tokens tokens)
    {
        var now = DateTimeOffset.UtcNow;
        // An expired token cannot be used while the provider still disallows renewal.
        if (now < tokens.EarliestRefresh && now >= tokens.Expires)
        {
            throw new InvalidOperationException($"ChatGPT cannot renew this session before {tokens.EarliestRefresh:u}.");
        }
        return now >= tokens.EarliestRefresh && now.AddMinutes(2) >= tokens.Expires;
    }

    /// <summary>
    /// Signs the named provider out of ChatGPT and optionally deletes its local registration.
    /// </summary>
    /// <remarks>
    /// By default, the next sign-in reuses the client ID and must match the saved account. Clearing the registration
    /// lets the user choose a different account on the next sign-in. It does not delete the app entry in ChatGPT.
    /// </remarks>
    /// <param name="providerName">The provider to sign out.</param>
    /// <param name="clear">Whether to delete the entire local registration, even if the provider is already signed out.</param>
    /// <param name="cancellationToken">Cancels remote revocation. Local cleanup still runs.</param>
    public async Task LogoutAsync(string providerName, bool clear, CancellationToken cancellationToken)
    {
        try
        {
            await SignOutAsync(providerName, cancellationToken);
        }
        catch (Exception) when (clear)
        {
            // An already signed-out or unreadable session must not prevent removal of the registration.
        }

        // Keep deletion outside the catch so the caller knows if the registration could not be removed.
        if (clear)
        {
            await store.ExecuteAsync(CredentialCategory.Provider, providerName.ToUpperInvariant(), CredentialValueType.ChatGptSession, (context, existing) =>
            {
                if (existing is not null)
                {
                    // Delete the external secret before removing the row that identifies it.
                    protection.Delete(existing);
                    context.Credentials.Remove(existing);
                }
                return Task.FromResult(true);
            }, CancellationToken.None);
            logger.LogInformation("Cleared the local ChatGPT registration for provider {ProviderName}.", providerName);
        }
    }

    /// <summary>
    /// Requests revocation of the refresh token and removes the local tokens while retaining the account registration.
    /// </summary>
    private async Task SignOutAsync(string providerName, CancellationToken cancellationToken)
    {
        bool revoked = false;
        await UpdateAsync(providerName, async session =>
        {
            if (session?.Tokens is not { } tokens)
            {
                throw new InvalidOperationException("This provider is already signed out of ChatGPT.");
            }

            try
            {
                using var http = clients.CreateClient(nameof(ChatGptAuthenticationSession));
                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = tokens.RefreshToken,
                    ["token_type_hint"] = "refresh_token",
                    ["client_id"] = session.Client
                });
                using var response = await http.PostAsync($"{Issuer}/api/accounts/oauth/revoke", form, cancellationToken);
                revoked = response.IsSuccessStatusCode;
            }
            catch (Exception)
            {
                // Revocation is best effort. Even a cancelled request must leave the provider signed out locally.
                revoked = false;
            }
            return session with { Tokens = null };
        }, CancellationToken.None);

        logger.LogInformation("Signed out of ChatGPT for provider {ProviderName}.", providerName);
        if (!revoked)
        {
            logger.LogWarning("Could not confirm revocation for provider {ProviderName}, so disconnect Evelyn in ChatGPT settings.", providerName);
        }
    }

    /// <summary>
    /// Reads the ChatGPT host ID from the application database or creates it on the first sign-in.
    /// </summary>
    /// <remarks>
    /// OpenAI uses this public identifier to attribute usage to an installation. Save it before opening the browser
    /// so concurrent or cancelled sign-ins and later restarts all use the same ID.
    /// </remarks>
    private Task<string> GetHostIdAsync(CancellationToken cancellationToken) =>
        store.ExecuteAsync(CredentialCategory.Host, "ChatGPT", CredentialValueType.ChatGptHostId, (context, existing) =>
        {
            // All providers in this installation share a host ID. Each provider keeps its own client ID in its session.
            if (existing is not null)
            {
                return Task.FromResult(Encoding.UTF8.GetString(existing.Value));
            }

            string hostId = $"urn:uuid:{Guid.NewGuid()}";
            context.Credentials.Add(new CredentialEntity
            {
                Id = Guid.NewGuid().ToString(),
                Category = CredentialCategory.Host,
                Key = "ChatGPT",
                Type = CredentialValueType.ChatGptHostId,
                StorageMethod = CredentialStorageMethod.Unencrypted,
                Value = Encoding.UTF8.GetBytes(hostId)
            });
            return Task.FromResult(hostId);
        }, cancellationToken);

    /// <summary>
    /// Reads the provider's registration and tokens without reserving the database writer.
    /// </summary>
    private async Task<Session?> ReadSessionAsync(string providerName, CancellationToken cancellationToken)
    {
        byte[]? payload = await store.ReadAsync(CredentialCategory.Provider, providerName.ToUpperInvariant(), CredentialValueType.ChatGptSession,
            protection.Read, cancellationToken);
        return payload is null ? null : JsonSerializer.Deserialize<Session>(payload);
    }

    /// <summary>
    /// Applies a change to the provider's saved session and returns the resulting session.
    /// </summary>
    /// <remarks>
    /// The store holds a SQLite write reservation while the callback reads and updates the current session.
    /// A database rollback cannot undo a Keychain or keyring write, so cleanup depends on which record committed.
    /// </remarks>
    private async Task<Session> UpdateAsync(string providerName, Func<Session?, Task<Session>> update, CancellationToken cancellationToken,
        CredentialStorageMethod? method = null)
    {
        // Until the transaction commits, a newly written external secret belongs to an uncommitted row.
        CredentialEntity? secretToDelete = null;
        try
        {
            // Honor cancellation before starting. Once OpenAI rotates or revokes a token, the database must record the change.
            cancellationToken.ThrowIfCancellationRequested();
            string key = providerName.ToUpperInvariant();
            var result = await store.ExecuteAsync(CredentialCategory.Provider, key, CredentialValueType.ChatGptSession, async (context, existing) =>
            {
                var saved = existing is null ? null : JsonSerializer.Deserialize<Session>(protection.Read(existing));
                var next = await update(saved);

                // A valid token returns the same session instance. Avoid rewriting the credential or creating a new OS secret.
                if (ReferenceEquals(next, saved))
                {
                    return (next, previous: null);
                }

                // Write a replacement without changing the old row's secret reference. Only an explicit sign-in
                // can change the storage method for this provider.
                var replacement = new CredentialEntity
                {
                    Id = existing?.Id ?? Guid.NewGuid().ToString(),
                    Category = CredentialCategory.Provider,
                    Key = key,
                    Type = CredentialValueType.ChatGptSession,
                    Value = []
                };
                secretToDelete = replacement;
                protection.Write(replacement, JsonSerializer.SerializeToUtf8Bytes(next), method ?? existing!.StorageMethod);
                if (existing is null)
                {
                    context.Credentials.Add(replacement);
                }
                else
                {
                    context.Credentials.Update(replacement);
                }
                return (next, previous: existing);
            }, CancellationToken.None);

            // ExecuteAsync returns only after commit. The new secret is now live and only the old one can be deleted.
            secretToDelete = result.previous;
            return result.next;
        }
        finally
        {
            // On rollback this still points to the uncommitted replacement. Database-only storage needs no external cleanup.
            if (secretToDelete is not null)
            {
                try
                {
                    protection.Delete(secretToDelete);
                }
                catch (Exception)
                {
                    logger.LogWarning("Could not remove an unused ChatGPT secret from OS storage.");
                }
            }
        }
    }

    /// <summary>
    /// Parses an OAuth token response into the credentials and renewal times saved for a ChatGPT provider.
    /// </summary>
    /// <returns>The new token set, or <see langword="null"/> if the account did not grant or no longer grants plan access.</returns>
    private static Tokens? ReadTokens(JsonElement body, Tokens? previous = null)
    {
        // A refresh response can omit an unchanged scope. An explicit scope replaces the previous grant.
        string? scope = body.TryGetProperty("scope", out var scopes) ? scopes.GetString() : previous?.Scope;
        if (scope?.Split(' ').Contains(PlanScope) != true)
        {
            return null;
        }

        // OpenAI can provide the earliest renewal time as Unix seconds or a timestamp. An absent value imposes no delay.
        var earliest = DateTimeOffset.MinValue;
        if (body.TryGetProperty("earliest_refresh_at", out var refresh) && refresh.ValueKind != JsonValueKind.Null)
        {
            earliest = refresh.ValueKind == JsonValueKind.Number ? DateTimeOffset.FromUnixTimeSeconds(refresh.GetInt64()) : refresh.GetDateTimeOffset();
        }

        // Always take both tokens from this exchange. Reusing the old refresh token after rotation can invalidate the session.
        if (body.GetProperty("access_token").GetString() is not { Length: > 0 } access
            || !body.TryGetProperty("refresh_token", out var token) || token.GetString() is not { Length: > 0 } refreshToken)
        {
            throw new InvalidOperationException("ChatGPT did not grant renewable access. Sign in again.");
        }

        // Keep the ID token verified during browser sign-in as the hint for the next sign-in.
        return new Tokens(access, refreshToken, previous?.IdToken ?? body.GetProperty("id_token").GetString()!, scope,
            DateTimeOffset.UtcNow.AddSeconds(body.GetProperty("expires_in").GetInt32()), earliest);
    }

    /// <summary>
    /// Represents the registration and account identity that remain after a provider signs out, plus its tokens while signed in.
    /// </summary>
    private sealed record Session(string Client, string Subject, Tokens? Tokens);

    /// <summary>
    /// Represents a ChatGPT authorization grant and the time window for renewing it.
    /// </summary>
    private sealed record Tokens(string AccessToken, string RefreshToken, string IdToken, string Scope, DateTimeOffset Expires, DateTimeOffset EarliestRefresh);
}
