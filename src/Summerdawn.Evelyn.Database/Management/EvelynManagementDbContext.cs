using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.Management;

/// <summary>
/// Provides EF Core access to the management Evelyn SQLite database that stores federation metadata.
/// </summary>
public sealed class EvelynManagementDbContext(DbContextOptions<EvelynManagementDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the approved federation grants for external callers.
    /// </summary>
    public DbSet<FederationGrantEntity> FederationGrants => Set<FederationGrantEntity>();

    /// <summary>
    /// Gets the federation peer agents that this instance may query.
    /// </summary>
    public DbSet<FederationPeerEntity> FederationPeers => Set<FederationPeerEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynManagementDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynManagementDbContext).FullName} does not have a namespace.");
}
