using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Provides EF Core access to the Evelyn application SQLite database.
/// </summary>
public sealed class EvelynAppDbContext(DbContextOptions<EvelynAppDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the saved external credentials.
    /// </summary>
    public DbSet<CredentialEntity> Credentials => Set<CredentialEntity>();

    /// <summary>
    /// Gets the approved federation grants for external callers.
    /// </summary>
    public DbSet<FederationGrantEntity> FederationGrants => Set<FederationGrantEntity>();

    /// <summary>
    /// Gets the federation peer agents that this instance may query.
    /// </summary>
    public DbSet<FederationPeerEntity> FederationPeers => Set<FederationPeerEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynAppDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynAppDbContext).FullName} does not have a namespace.");
}
