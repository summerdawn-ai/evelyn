using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.Graph;

/// <summary>
/// Provides EF Core access to the Evelyn SQLite graph database.
/// </summary>
public sealed class EvelynGraphDbContext(DbContextOptions<EvelynGraphDbContext> options)
    : EvelynDbContextBase(options)
{
    /// <summary>
    /// Gets the graph contacts.
    /// </summary>
    public DbSet<ContactEntity> Contacts => Set<ContactEntity>();

    /// <summary>
    /// Gets the graph contact identities.
    /// </summary>
    public DbSet<ContactIdentityEntity> ContactIdentities => Set<ContactIdentityEntity>();

    /// <summary>
    /// Gets the graph interactions.
    /// </summary>
    public DbSet<InteractionEntity> Interactions => Set<InteractionEntity>();

    /// <summary>
    /// Gets the graph participations.
    /// </summary>
    public DbSet<ParticipationEntity> Participations => Set<ParticipationEntity>();

    /// <summary>
    /// Gets the graph contact attributes.
    /// </summary>
    public DbSet<ContactAttributeEntity> ContactAttributes => Set<ContactAttributeEntity>();

    /// <summary>
    /// Gets the graph contact notes.
    /// </summary>
    public DbSet<ContactNoteEntity> ContactNotes => Set<ContactNoteEntity>();

    /// <summary>
    /// Gets the graph interaction attributes.
    /// </summary>
    public DbSet<InteractionAttributeEntity> InteractionAttributes => Set<InteractionAttributeEntity>();

    /// <summary>
    /// Gets the graph interaction notes.
    /// </summary>
    public DbSet<InteractionNoteEntity> InteractionNotes => Set<InteractionNoteEntity>();

    /// <summary>
    /// Gets the conversion and refinement runs.
    /// </summary>
    public DbSet<RunEntity> Runs => Set<RunEntity>();

    /// <inheritdoc />
    protected override string ResourceNamespace => typeof(EvelynGraphDbContext).Namespace
        ?? throw new InvalidOperationException($"{typeof(EvelynGraphDbContext).FullName} does not have a namespace.");

}
