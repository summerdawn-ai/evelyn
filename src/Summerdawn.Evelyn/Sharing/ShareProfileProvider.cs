using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Management;

namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Loads approved sharing profiles from the management database.
/// </summary>
public sealed class ShareProfileProvider(IDbContextFactory<EvelynManagementDbContext> dbContextFactory, IShareContext shareContext,
    ILogger<ShareProfileProvider> logger) : IShareProfileProvider
{
    /// <inheritdoc />
    public async Task<ShareProfile?> GetCurrentProfileAsync(CancellationToken cancellationToken = default)
    {
        string? shareId = shareContext.ShareId;
        if (string.IsNullOrWhiteSpace(shareId))
        {
            logger.LogWarning("A share profile was requested without an authenticated share identity.");
            return null;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.ShareGrants.AsNoTracking().FirstOrDefaultAsync(share => share.Id == shareId, cancellationToken);
        if (grant is null)
        {
            logger.LogWarning("No share grant was found for share {ShareId}.", shareId);
            return null;
        }

        return CreateProfile(grant);
    }

    /// <inheritdoc />
    public async Task<ShareProfile?> GetProfileByApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var grant = await dbContext.ShareGrants.AsNoTracking().FirstOrDefaultAsync(share => share.ApiKey == apiKey, cancellationToken);
        return grant is null ? null : CreateProfile(grant);
    }

    /// <summary>
    /// Converts a stored grant into the runtime profile, splitting the persisted allowlist into individual table names.
    /// </summary>
    private static ShareProfile CreateProfile(ShareGrantEntity grant)
    {
        string[] allowedTables = grant.AllowedTables
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new ShareProfile(grant.Id, grant.Name, grant.PolicyText, allowedTables);
    }
}
