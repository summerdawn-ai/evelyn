using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Management;

namespace Summerdawn.Evelyn.Federation;

/// <summary>
/// Loads approved federation grants from the management database.
/// </summary>
public sealed class FederationGrantProvider(IDbContextFactory<EvelynManagementDbContext> dbContextFactory, IFederationContext federationContext,
    ILogger<FederationGrantProvider> logger) : IFederationGrantProvider
{
    /// <inheritdoc />
    public async Task<FederationGrant?> GetCurrentGrantAsync(CancellationToken cancellationToken = default)
    {
        string? federationGrantId = federationContext.FederationGrantId;
        if (string.IsNullOrWhiteSpace(federationGrantId))
        {
            logger.LogWarning("A federation grant was requested without an authenticated federation grant identity.");
            return null;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.FederationGrants.AsNoTracking().FirstOrDefaultAsync(federationGrant => federationGrant.Id == federationGrantId, cancellationToken);
        if (grant is null)
        {
            logger.LogWarning("No federation grant was found for grant {FederationGrantId}.", federationGrantId);
            return null;
        }

        return new FederationGrant(grant.Id, grant.Name, grant.PolicyText);
    }

    /// <inheritdoc />
    public async Task<FederationGrant?> GetGrantByApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.FederationGrants.AsNoTracking().FirstOrDefaultAsync(federationGrant => federationGrant.ApiKey == apiKey, cancellationToken);
        return grant is null ? null : new FederationGrant(grant.Id, grant.Name, grant.PolicyText);
    }
}
