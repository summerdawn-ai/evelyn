using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Provides EF Core access to the derived Evelyn SQLite database.
/// </summary>
public sealed class EvelynDerivedDbContext(DbContextOptions<EvelynDerivedDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the derived contacts.
    /// </summary>
    public DbSet<ContactEntity> Contacts => Set<ContactEntity>();

    /// <summary>
    /// Gets the derived contact identities.
    /// </summary>
    public DbSet<ContactIdentityEntity> ContactIdentities => Set<ContactIdentityEntity>();

    /// <summary>
    /// Gets the derived interactions.
    /// </summary>
    public DbSet<InteractionEntity> Interactions => Set<InteractionEntity>();

    /// <summary>
    /// Gets the derived participations.
    /// </summary>
    public DbSet<ParticipationEntity> Participations => Set<ParticipationEntity>();

    /// <summary>
    /// Gets the derived contact attributes.
    /// </summary>
    public DbSet<ContactAttributeEntity> ContactAttributes => Set<ContactAttributeEntity>();

    /// <summary>
    /// Gets the derived contact notes.
    /// </summary>
    public DbSet<ContactNoteEntity> ContactNotes => Set<ContactNoteEntity>();

    /// <summary>
    /// Gets the derived interaction attributes.
    /// </summary>
    public DbSet<InteractionAttributeEntity> InteractionAttributes => Set<InteractionAttributeEntity>();

    /// <summary>
    /// Gets the derived interaction notes.
    /// </summary>
    public DbSet<InteractionNoteEntity> InteractionNotes => Set<InteractionNoteEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynDerivedDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynDerivedDbContext).FullName} does not have a namespace.");

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureComputedStates(modelBuilder);
    }

    /// <summary>
    /// Configures the user-facing state columns as computed values derived from worker-eligibility flags.
    /// </summary>
    private static void ConfigureComputedStates(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContactEntity>()
            .Property(candidate => candidate.State)
            .HasComputedColumnSql(
                """
                CASE
                    WHEN NeedsDeduplication = 1 THEN 'Provisional'
                    WHEN NeedsEnrichment = 1 THEN 'Draft'
                    WHEN NeedsRollup = 1 THEN 'Enriched'
                    ELSE 'RolledUp'
                END
                """,
                stored: true);

        modelBuilder.Entity<InteractionEntity>()
            .Property(candidate => candidate.State)
            .HasComputedColumnSql(
                """
                CASE
                    WHEN NeedsEnrichment = 1 THEN 'Draft'
                    ELSE 'Enriched'
                END
                """,
                stored: true);
    }
}
