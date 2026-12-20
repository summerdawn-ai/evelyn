using System.Globalization;

using Microsoft.EntityFrameworkCore;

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

    /// <summary>
    /// Appends a terminal stage result using the same UTC timestamp format as the raw import history.
    /// </summary>
    public Task RecordPipelineRunAsync(string operation, string type, DateTime startedAtUtc, string state, string detailsJson, string? lastErrorResponseJson = null)
    {
        // A direct insert preserves the actual start time and never retries tracked changes from a failed graph save.
        string id = Guid.NewGuid().ToString("D");
        string created = startedAtUtc.ToString("O", CultureInfo.InvariantCulture);
        string updated = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        return Database.ExecuteSqlAsync($"""
            INSERT INTO PipelineRun (Id, Operation, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc)
            VALUES ({id}, {operation}, {type}, {state}, {detailsJson}, {lastErrorResponseJson}, {created}, {updated});
            """);
    }
}
