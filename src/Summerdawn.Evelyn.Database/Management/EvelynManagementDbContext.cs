using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.Management;

/// <summary>
/// Provides EF Core access to the management Evelyn SQLite database that stores sharing metadata.
/// </summary>
public sealed class EvelynManagementDbContext(DbContextOptions<EvelynManagementDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the approved share grants that give external callers restricted read access.
    /// </summary>
    public DbSet<ShareGrantEntity> ShareGrants => Set<ShareGrantEntity>();

    /// <summary>
    /// Gets the external peer agents that this instance may query.
    /// </summary>
    public DbSet<ExternalPeerEntity> ExternalPeers => Set<ExternalPeerEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynManagementDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynManagementDbContext).FullName} does not have a namespace.");
}
