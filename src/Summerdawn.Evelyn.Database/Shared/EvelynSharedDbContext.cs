using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Shared.Entities;

namespace Summerdawn.Evelyn.Database.Shared;

/// <summary>
/// Provides EF Core access to the shared Evelyn SQLite database.
/// </summary>
public sealed class EvelynSharedDbContext(DbContextOptions<EvelynSharedDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the cached LinkedIn profiles.
    /// </summary>
    public DbSet<LinkedInProfileEntity> LinkedInProfiles => Set<LinkedInProfileEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynSharedDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynSharedDbContext).FullName} does not have a namespace.");

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
    }
}
