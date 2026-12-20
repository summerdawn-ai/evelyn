using System.Text.RegularExpressions;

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
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeToStringConverter>();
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
    /// Executes a read-only SQL query against the database.
    /// </summary>
    /// <param name="sql">The SELECT or WITH statement to execute.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(string sql, CancellationToken cancellationToken = default)
    {
        // We are not doing a deeper guard because the database is already opened read-only.
        if (!Regex.IsMatch(sql, @"^\s*(?:--[^\r\n]*\r?\n|/\*.*?\*/\s*)*(?:SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            throw new ArgumentException("Only SELECT and WITH queries are allowed.", nameof(sql));
        }

        var connectionStringBuilder = new SqliteConnectionStringBuilder($"Data Source={DatabasePath}")
        {
            Mode = SqliteOpenMode.ReadOnly,
        };

        await using var readOnlyConnection = new SqliteConnection(connectionStringBuilder.ConnectionString);
        await readOnlyConnection.OpenAsync(cancellationToken);

        await using var command = readOnlyConnection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<IReadOnlyDictionary<string, object?>>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <inheritdoc />
    public sealed override int SaveChanges() => SaveChanges(acceptAllChangesOnSuccess: true);

    /// <inheritdoc />
    public sealed override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetAuditTimestamps();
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
