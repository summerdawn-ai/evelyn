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
    }
}
