using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Provides manifest-driven schema, migration, and read-only query helpers for Evelyn SQLite EF Core contexts.
/// </summary>
public abstract class EvelynDbContextBase(DbContextOptions options) : DbContext(options)
{
    /// <summary>
    /// Gets the embedded-resource namespace used to resolve manifests and SQL files.
    /// </summary>
    protected abstract string ResourceNamespace { get; }

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcNullableDateTimeConverter>();
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ApplyEnumStringConversions(modelBuilder);
    }

    private string DatabasePath =>
        Database.GetDbConnection() is SqliteConnection sqliteConnection
            && !string.IsNullOrWhiteSpace(sqliteConnection.DataSource)
            ? sqliteConnection.DataSource
            : throw new InvalidOperationException("The configured SQLite data source could not be determined.");

    /// <summary>
    /// Creates the database schema by executing the SQL files listed in <c>schema.json</c>.
    /// </summary>
    public Task CreateAsync(CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.CreateAsync(Database, DatabasePath, ResourceNamespace, cancellationToken);

    /// <summary>
    /// Applies pending migrations by executing the SQL files listed in <c>migrations.json</c>.
    /// </summary>
    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.MigrateAsync(Database, DatabasePath, ResourceNamespace, cancellationToken);

    /// <summary>
    /// Executes a read-only SQL query against the database.
    /// </summary>
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(string sql, CancellationToken cancellationToken = default) =>
        ManifestSqlRunner.ExecuteReadOnlyQueryAsync(Database, DatabasePath, sql, cancellationToken);

    /// <inheritdoc />
    public sealed override int SaveChanges() => SaveChanges(acceptAllChangesOnSuccess: true);

    /// <inheritdoc />
    public sealed override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetAuditTimestamps();
        NormalizeUtcDateTimeProperties();
        OnSavingChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public sealed override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);

    /// <inheritdoc />
    public sealed override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        SetAuditTimestamps();
        NormalizeUtcDateTimeProperties();
        OnSavingChanges();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Runs just before EF Core persists pending changes.
    /// </summary>
    protected virtual void OnSavingChanges()
    {
    }

    /// <summary>
    /// Applies centralized UTC audit timestamps to added and modified tracked entities.
    /// </summary>
    private void SetAuditTimestamps()
    {
        var entries = ChangeTracker
            .Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified);
        var utcNow = DateTime.UtcNow;

        foreach (var entry in entries)
        {
            if (entry.Entity is IHasCreatedUtc)
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Property(nameof(IHasCreatedUtc.CreatedUtc)).CurrentValue = utcNow;
                }
                else
                {
                    entry.Property(nameof(IHasCreatedUtc.CreatedUtc)).IsModified = false;
                }
            }

            if (entry.Entity is IHasLastUpdatedUtc)
            {
                entry.Property(nameof(IHasLastUpdatedUtc.LastUpdatedUtc)).CurrentValue = utcNow;
            }
        }
    }

    /// <summary>
    /// Normalizes settable UTC date/time properties before EF Core persists tracked entities.
    /// </summary>
    private void NormalizeUtcDateTimeProperties()
    {
        var entries = ChangeTracker
            .Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified);

        foreach (var entry in entries)
        {
            foreach (var property in entry.Properties.Where(property => property.Metadata.Name.EndsWith("Utc", StringComparison.Ordinal)))
            {
                if (property.Metadata.ClrType == typeof(DateTime) && property.CurrentValue is DateTime dateTimeValue)
                {
                    property.CurrentValue = UtcDateTimeConverter.NormalizeUtc(dateTimeValue);
                    continue;
                }

                if (property.Metadata.ClrType == typeof(DateTime?) && property.CurrentValue is DateTime nullableDateTimeValue)
                {
                    property.CurrentValue = UtcDateTimeConverter.NormalizeUtc(nullableDateTimeValue);
                }
            }
        }
    }

    /// <summary>
    /// Configures all enum properties in the model to persist as strings in SQLite.
    /// </summary>
    private static void ApplyEnumStringConversions(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var clrType = property.ClrType;
                var nullableUnderlyingType = Nullable.GetUnderlyingType(clrType);
                var enumType = clrType.IsEnum ? clrType : nullableUnderlyingType?.IsEnum == true ? nullableUnderlyingType : null;
                if (enumType is null)
                {
                    continue;
                }

                var converterType = typeof(EnumToStringConverter<>).MakeGenericType(enumType);
                var converter = (ValueConverter)Activator.CreateInstance(converterType)!;
                property.SetValueConverter(converter);
            }
        }
    }
}
