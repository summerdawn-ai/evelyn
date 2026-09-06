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

    // SQLite always stores its schema table on the first b-tree page, and that page is not listed in the schema itself.
    private const long SqliteSchemaRootPage = 1;

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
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
    public Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(string sql, CancellationToken cancellationToken = default) =>
        ExecuteReadOnlyQueryAsync(sql, ensureTableAllowed: null, cancellationToken);

    /// <summary>
    /// Executes a read-only SQL query against the database after checking every table the query would read.
    /// </summary>
    /// <param name="sql">The SELECT or WITH statement to execute.</param>
    /// <param name="ensureTableAllowed">An optional callback that receives each table the query reads and throws when the caller may not read it.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <remarks>
    /// The table check asks SQLite which tables the compiled statement opens, so it also covers tables reached
    /// through views, comma joins, and subqueries, and cannot be fooled by comments or string literals.
    /// </remarks>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReadOnlyQueryAsync(string sql, Action<string>? ensureTableAllowed,
        CancellationToken cancellationToken = default)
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

        if (ensureTableAllowed is not null)
        {
            await EnsureTablesAllowedAsync(readOnlyConnection, sql, ensureTableAllowed, cancellationToken);
        }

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

    /// <summary>
    /// Asks SQLite which tables the statement opens for reading and runs the caller's check for each of them.
    /// </summary>
    /// <remarks>
    /// <c>EXPLAIN</c> compiles the statement without running it and lists the cursors it opens. Each
    /// <c>OpenRead</c> cursor names a b-tree root page, which the schema maps back to its owning table, so
    /// query-local names such as common table expressions and ephemeral cursors are naturally excluded.
    /// </remarks>
    private static async Task EnsureTablesAllowedAsync(SqliteConnection connection, string sql, Action<string> ensureTableAllowed,
        CancellationToken cancellationToken)
    {
        var tablesByRootPage = new Dictionary<long, string> { [SqliteSchemaRootPage] = "sqlite_master" };
        await using (var schemaCommand = connection.CreateCommand())
        {
            schemaCommand.CommandText = "SELECT rootpage, tbl_name FROM sqlite_master WHERE rootpage IS NOT NULL AND rootpage > 0";
            await using var schemaReader = await schemaCommand.ExecuteReaderAsync(cancellationToken);
            while (await schemaReader.ReadAsync(cancellationToken))
            {
                tablesByRootPage[schemaReader.GetInt64(0)] = schemaReader.GetString(1);
            }
        }

        await using var explainCommand = connection.CreateCommand();
        explainCommand.CommandText = $"EXPLAIN {sql}";
        await using var explainReader = await explainCommand.ExecuteReaderAsync(cancellationToken);
        int opcodeOrdinal = explainReader.GetOrdinal("opcode");
        int rootPageOrdinal = explainReader.GetOrdinal("p2");

        var checkedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await explainReader.ReadAsync(cancellationToken))
        {
            if (!string.Equals(explainReader.GetString(opcodeOrdinal), "OpenRead", StringComparison.Ordinal))
            {
                continue;
            }

            long rootPage = explainReader.GetInt64(rootPageOrdinal);
            // An unmapped root page is not something we can attribute, so report it rather than allowing it.
            string tableName = tablesByRootPage.TryGetValue(rootPage, out string? name) ? name : $"unknown table (root page {rootPage})";
            if (checkedTables.Add(tableName))
            {
                ensureTableAllowed(tableName);
            }
        }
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
