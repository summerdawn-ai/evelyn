using System.Security.Cryptography;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Manages federation grants and validates federation peers against their remote policy endpoint.
/// </summary>
public sealed class FederationService(IDbContextFactory<EvelynAppDbContext> dbContextFactory, A2AClient a2aClient, ILogger<FederationService> logger)
{
    /// <summary>
    /// Lists federation grants.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The configured grants ordered by name.</returns>
    public async Task<IReadOnlyList<FederationGrantResponse>> ListGrantsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.FederationGrants.AsNoTracking()
            .OrderBy(grant => grant.Name)
            .Select(grant => new FederationGrantResponse(grant.Id, grant.Name, grant.PolicyText, grant.ApiKey, grant.CreatedUtc, grant.LastUpdatedUtc))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Creates a federation grant and generates its API key.
    /// </summary>
    /// <param name="request">The grant name and policy to save.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The created grant, including its administrator API key.</returns>
    public async Task<FederationGrantResponse> CreateGrantAsync(CreateFederationGrantRequest request, CancellationToken cancellationToken = default)
    {
        string name = RequireText(request.Name, nameof(request.Name));
        string policyText = RequireText(request.PolicyText, nameof(request.PolicyText));
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await EnsureGrantNameAvailableAsync(dbContext, name, excludingId: null, cancellationToken);

        var grant = new FederationGrantEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            ApiKey = CreateApiKey(),
            PolicyText = policyText,
        };
        dbContext.FederationGrants.Add(grant);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Created federation grant {FederationGrantName}.", grant.Name);
        return ToResponse(grant);
    }

    /// <summary>
    /// Gets a federation grant by identifier.
    /// </summary>
    /// <param name="id">The grant identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The grant, including its administrator API key, or <see langword="null" /> when it does not exist.</returns>
    public async Task<FederationGrantResponse?> GetGrantAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.FederationGrants.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return grant is null ? null : ToResponse(grant);
    }

    /// <summary>
    /// Updates a federation grant's name and policy without rotating its API key.
    /// </summary>
    /// <param name="id">The grant identifier.</param>
    /// <param name="request">The updated grant name and policy.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The updated grant, including its administrator API key, or <see langword="null" /> when it does not exist.</returns>
    public async Task<FederationGrantResponse?> UpdateGrantAsync(string id, UpdateFederationGrantRequest request, CancellationToken cancellationToken = default)
    {
        string name = RequireText(request.Name, nameof(request.Name));
        string policyText = RequireText(request.PolicyText, nameof(request.PolicyText));
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.FederationGrants.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (grant is null)
        {
            return null;
        }

        await EnsureGrantNameAvailableAsync(dbContext, name, grant.Id, cancellationToken);
        grant.Name = name;
        grant.PolicyText = policyText;
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated federation grant {FederationGrantName}.", grant.Name);
        return ToResponse(grant);
    }

    /// <summary>
    /// Deletes a federation grant.
    /// </summary>
    /// <param name="id">The grant identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns><see langword="true" /> when the grant was deleted; otherwise, <see langword="false" />.</returns>
    public async Task<bool> DeleteGrantAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.FederationGrants.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (grant is null)
        {
            return false;
        }

        dbContext.FederationGrants.Remove(grant);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Deleted federation grant {FederationGrantName}.", grant.Name);
        return true;
    }

    /// <summary>
    /// Lists federation peers.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The configured peers ordered by name.</returns>
    public async Task<IReadOnlyList<FederationPeerResponse>> ListPeersAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.FederationPeers.AsNoTracking()
            .OrderBy(peer => peer.Name)
            .Select(peer => new FederationPeerResponse(peer.Id, peer.Name, peer.EndpointUrl, peer.ApiKey, peer.PolicyText, peer.CreatedUtc, peer.LastUpdatedUtc))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Gets one federation peer with its administrator-editable API key.
    /// </summary>
    /// <param name="id">The peer identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The peer details, including its API key, or <see langword="null" /> when it does not exist.</returns>
    public async Task<FederationPeerResponse?> GetPeerAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var peer = await dbContext.FederationPeers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return peer is null ? null : ToResponse(peer);
    }

    /// <summary>
    /// Gets one federation peer by its case-insensitive friendly name.
    /// </summary>
    /// <param name="name">The peer name.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns>The peer details, including its API key, or <see langword="null" /> when it does not exist.</returns>
    public async Task<FederationPeerResponse?> GetPeerByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        string normalizedName = RequireText(name, nameof(name));
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var peer = await dbContext.FederationPeers.AsNoTracking()
            .SingleOrDefaultAsync(item => EF.Functions.Collate(item.Name, "NOCASE") == normalizedName, cancellationToken);
        return peer is null ? null : ToResponse(peer);
    }

    /// <summary>
    /// Creates a federation peer after validating its endpoint and API key unless validation is skipped.
    /// </summary>
    /// <param name="request">The peer name, endpoint, API key, and validation behavior to save.</param>
    /// <param name="cancellationToken">The token used to cancel the database and HTTP operations.</param>
    /// <returns>The created peer, including its administrator API key and validated policy when available.</returns>
    public async Task<FederationPeerResponse> CreatePeerAsync(CreateFederationPeerRequest request, CancellationToken cancellationToken = default)
    {
        string name = RequireText(request.Name, nameof(request.Name));
        string apiKey = RequireText(request.ApiKey, nameof(request.ApiKey));
        string endpointUrl = NormalizeEndpointUrl(request.EndpointUrl);
        string? policyText = request.SkipValidation ? null : await ValidatePeerAsync(name, endpointUrl, apiKey, cancellationToken);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await EnsurePeerNameAvailableAsync(dbContext, name, excludingId: null, cancellationToken);

        var peer = new FederationPeerEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            ApiKey = apiKey,
            EndpointUrl = endpointUrl,
            PolicyText = policyText,
        };
        dbContext.FederationPeers.Add(peer);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Created federation peer {FederationPeerName}.", peer.Name);
        return ToResponse(peer);
    }

    /// <summary>
    /// Updates a federation peer after validating its endpoint and API key unless validation is skipped.
    /// </summary>
    /// <param name="id">The peer identifier.</param>
    /// <param name="request">The updated peer name, endpoint, API key, and validation behavior.</param>
    /// <param name="cancellationToken">The token used to cancel the database and HTTP operations.</param>
    /// <returns>The updated peer, including its administrator API key, or <see langword="null" /> when it does not exist.</returns>
    public async Task<FederationPeerResponse?> UpdatePeerAsync(string id, UpdateFederationPeerRequest request, CancellationToken cancellationToken = default)
    {
        string name = RequireText(request.Name, nameof(request.Name));
        string apiKey = RequireText(request.ApiKey, nameof(request.ApiKey));
        string endpointUrl = NormalizeEndpointUrl(request.EndpointUrl);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var peer = await dbContext.FederationPeers.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (peer is null)
        {
            return null;
        }

        string? policyText = request.SkipValidation ? null : await ValidatePeerAsync(name, endpointUrl, apiKey, cancellationToken);
        await EnsurePeerNameAvailableAsync(dbContext, name, peer.Id, cancellationToken);
        peer.Name = name;
        peer.ApiKey = apiKey;
        peer.EndpointUrl = endpointUrl;
        peer.PolicyText = policyText;
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated federation peer {FederationPeerName}.", peer.Name);
        return ToResponse(peer);
    }

    /// <summary>
    /// Deletes a federation peer.
    /// </summary>
    /// <param name="id">The peer identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the database operation.</param>
    /// <returns><see langword="true" /> when the peer was deleted; otherwise, <see langword="false" />.</returns>
    public async Task<bool> DeletePeerAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var peer = await dbContext.FederationPeers.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (peer is null)
        {
            return false;
        }

        dbContext.FederationPeers.Remove(peer);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Deleted federation peer {FederationPeerName}.", peer.Name);
        return true;
    }

    private async Task<string> ValidatePeerAsync(string peerName, string endpointUrl, string apiKey, CancellationToken cancellationToken)
    {
        FederationPolicyResponse policy;
        try
        {
            policy = await a2aClient.GetPolicyAsync(endpointUrl, apiKey, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Could not validate federation peer {FederationPeerName} because its policy endpoint request failed.", peerName);
            throw new ArgumentException($"The federation peer '{peerName}' rejected its policy validation request.", exception);
        }

        if (policy is null || string.IsNullOrWhiteSpace(policy.Name) || string.IsNullOrWhiteSpace(policy.PolicyText))
        {
            logger.LogWarning("Could not validate federation peer {FederationPeerName} because its policy endpoint returned no usable policy.", peerName);
            throw new ArgumentException($"The federation peer '{peerName}' did not return a usable caller policy.");
        }

        logger.LogInformation("Validated the federation policy for peer {FederationPeerName}.", peerName);
        return policy.PolicyText.Trim();
    }

    private static async Task EnsureGrantNameAvailableAsync(EvelynAppDbContext dbContext, string name, string? excludingId, CancellationToken cancellationToken)
    {
        bool exists = await dbContext.FederationGrants.AnyAsync(grant =>
            EF.Functions.Collate(grant.Name, "NOCASE") == name && grant.Id != excludingId, cancellationToken);
        if (exists)
        {
            throw new InvalidOperationException($"A federation grant named '{name}' already exists.");
        }
    }

    private static async Task EnsurePeerNameAvailableAsync(EvelynAppDbContext dbContext, string name, string? excludingId, CancellationToken cancellationToken)
    {
        bool exists = await dbContext.FederationPeers.AnyAsync(peer =>
            EF.Functions.Collate(peer.Name, "NOCASE") == name && peer.Id != excludingId, cancellationToken);
        if (exists)
        {
            throw new InvalidOperationException($"A federation peer named '{name}' already exists.");
        }
    }

    private static string RequireText(string? value, string parameterName)
    {
        string text = value?.Trim() ?? string.Empty;
        return text.Length > 0 ? text : throw new ArgumentException($"{parameterName} is required.", parameterName);
    }

    private static string NormalizeEndpointUrl(string? endpointUrl)
    {
        string value = RequireText(endpointUrl, nameof(endpointUrl));
        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new ArgumentException("EndpointUrl must be an absolute HTTP or HTTPS URL without a query string or fragment.", nameof(endpointUrl));
        }

        return endpoint.AbsoluteUri.TrimEnd('/');
    }

    private static string CreateApiKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static FederationGrantResponse ToResponse(FederationGrantEntity grant) =>
        new(grant.Id, grant.Name, grant.PolicyText, grant.ApiKey, grant.CreatedUtc, grant.LastUpdatedUtc);

    private static FederationPeerResponse ToResponse(FederationPeerEntity peer) =>
        new(peer.Id, peer.Name, peer.EndpointUrl, peer.ApiKey, peer.PolicyText, peer.CreatedUtc, peer.LastUpdatedUtc);
}
