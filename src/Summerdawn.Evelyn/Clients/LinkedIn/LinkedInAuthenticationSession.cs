using System.Text.Json;

using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Manages explicit LinkedIn login and supplies the configured or saved access token without prompting.
/// </summary>
public sealed class LinkedInAuthenticationSession(HttpClient client, IOptions<LinkedInConnectorOptions> options, CredentialStore store,
    CredentialProtection protection, ILogger<LinkedInAuthenticationSession> logger)
{
    private const string Connector = "LinkedIn";
    private const string Scope = "r_dma_portability_3rd_party";
    private const string TokenEndpoint = "https://auth.summerdawn.ai/linkedin/oauth/token";
    private const string ProfileEndpoint = "https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=PROFILE&start=0";

    private sealed record Login(string UserId, string AccessToken, DateTimeOffset ExpiresAt);

    internal bool IsInteractive => options.Value.Credential.IsInteractive;

    /// <summary>
    /// Signs in through the system browser and a localhost callback.
    /// </summary>
    public Task LoginBrowserAsync(bool unencrypted = false, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(LinkedInAuthenticationReceiver.AuthorizeAsync, unencrypted, cancellationToken);

    /// <summary>
    /// Exchanges the browser authorization code and replaces the saved login only after verifying LinkedIn API access.
    /// </summary>
    internal async Task LoginCoreAsync(Func<string, CancellationToken, Task<string>> authorize, bool unencrypted = false,
        CancellationToken cancellationToken = default)
    {
        string userId = RequireInteractiveLogin();
        logger.LogInformation("Starting LinkedIn login.");
        string code = await authorize(Scope, cancellationToken);
        var login = await ExchangeAsync(code, userId, cancellationToken);
        string member = await GetMemberAsync(login.AccessToken, cancellationToken);

        var replacement = new CredentialEntity
        {
            Id = Guid.NewGuid().ToString(),
            Category = CredentialCategory.Connector,
            Key = Connector,
            Type = CredentialValueType.LinkedInAccessToken,
            Value = [],
        };
        protection.Write(replacement, JsonSerializer.SerializeToUtf8Bytes(login), CredentialProtection.SelectMethod(unencrypted));
        CredentialEntity? previous;
        try
        {
            previous = await store.ExecuteAsync(CredentialCategory.Connector, Connector, CredentialValueType.LinkedInAccessToken, (context, existing) =>
            {
                if (existing is null)
                {
                    context.Credentials.Add(replacement);
                }
                else
                {
                    replacement.Id = existing.Id;
                    context.Credentials.Update(replacement);
                }
                return Task.FromResult(existing);
            }, cancellationToken);
        }
        catch
        {
            // On keyring-backed systems the new secret already exists even if the database transaction failed.
            DeleteUnusedSecret(replacement);
            throw;
        }

        if (previous is not null)
        {
            DeleteUnusedSecret(previous);
        }
        logger.LogInformation("Saved LinkedIn login as {AccountName} using {StorageMethod} storage.", member, replacement.StorageMethod);
    }

    /// <summary>
    /// Removes the local login without revoking LinkedIn consent.
    /// </summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        RequireInteractiveLogin();
        await store.ExecuteAsync(CredentialCategory.Connector, Connector, CredentialValueType.LinkedInAccessToken, (context, existing) =>
        {
            if (existing is not null)
            {
                // Delete the secret first to avoid orphaning it. Retrying logout is safe if the secret is already gone.
                protection.Delete(existing);
                context.Credentials.Remove(existing);
            }
            return Task.FromResult(true);
        }, cancellationToken);
        logger.LogInformation("Removed the local LinkedIn login.");
    }

    /// <summary>
    /// Reads the saved login on each request so a running process observes logout and reauthorization.
    /// </summary>
    internal async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var credential = options.Value.Credential;
        credential.Validate();
        if (!IsInteractive)
        {
            return credential.AccessToken!;
        }

        // Expired LinkedIn tokens require explicit login, so this lookup never needs to reserve the writer for renewal.
        byte[]? payload = await store.ReadAsync(CredentialCategory.Connector, Connector, CredentialValueType.LinkedInAccessToken, protection.Read, cancellationToken);
        var login = payload is null ? null : JsonSerializer.Deserialize<Login>(payload);
        if (login is null || login.ExpiresAt <= DateTimeOffset.UtcNow || !string.Equals(login.UserId, options.Value.UserId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("LinkedIn login is required for this user. Run 'evelyn login connector LinkedIn' with the same settings.");
        }
        return login.AccessToken;
    }

    private void DeleteUnusedSecret(CredentialEntity credential)
    {
        try
        {
            protection.Delete(credential);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not remove an unused OS-protected LinkedIn secret because {FailureReason}.", exception.Message);
        }
    }

    private string RequireInteractiveLogin()
    {
        if (!IsInteractive)
        {
            throw new InvalidOperationException("LinkedIn login and logout require credential type 'InteractiveLoginCredential'.");
        }
        return !string.IsNullOrWhiteSpace(options.Value.UserId) ? options.Value.UserId
            : throw new InvalidOperationException("The LinkedIn connector is missing its user ID.");
    }

    private async Task<Login> ExchangeAsync(string code, string userId, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code });
        using var response = await client.PostAsync(TokenEndpoint, form, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var root = document.RootElement;
        string? token = root.GetProperty("access_token").GetString();
        if (string.IsNullOrWhiteSpace(token) || !string.Equals(root.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase)
            || !root.GetProperty("expires_in").TryGetInt32(out int seconds) || seconds <= 0
            || (root.TryGetProperty("scope", out var scope) && scope.GetString() != Scope))
        {
            throw new InvalidOperationException("The LinkedIn bridge did not return a valid Member Data Portability token.");
        }

        return new Login(userId, token, DateTimeOffset.UtcNow.AddSeconds(seconds));
    }

    private async Task<string> GetMemberAsync(string accessToken, CancellationToken cancellationToken)
    {
        // Verify DMA access with the candidate token, independently of the currently saved session.
        using var request = new HttpRequestMessage(HttpMethod.Get, ProfileEndpoint);
        LinkedInDmaAuthenticationHandler.Authorize(request, accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var profile = document.RootElement.GetProperty("elements")[0].GetProperty("snapshotData")[0];
        string member = string.Join(" ", profile.EnumerateObject()
            .Where(field => field.Name is "First Name" or "Last Name" or "firstName" or "lastName")
            .Select(field => field.Value.GetString())).Trim();
        member = new string(member.Where(c => !char.IsControl(c)).ToArray());
        return member.Length > 0 ? member : throw new InvalidOperationException("LinkedIn did not return a member name.");
    }
}
