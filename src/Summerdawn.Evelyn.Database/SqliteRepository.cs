using System.Text.RegularExpressions;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Provides shared SQLite repository behavior.
/// </summary>
public abstract class SqliteRepository(string databasePath) : IDisposable, IAsyncDisposable
{
    private readonly string connectionString = BuildConnectionString(databasePath);
    private SqliteConnection? activeConnection;
    private SqliteTransaction? activeTransaction;

    /// <summary>
    /// Gets the database path for this repository.
    /// </summary>
    protected string DatabasePath { get; } = databasePath;

    /// <summary>
    /// Gets the embedded-resource namespace used to resolve manifests and SQL files.
    /// </summary>
    protected virtual string ResourceNamespace => GetType().Namespace
        ?? throw new InvalidOperationException($"{GetType().FullName} does not have a namespace.");

    /// <summary>
    /// Opens and returns a new connection to the database.
    /// </summary>
    protected SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();

        return connection;
    }

    /// <summary>
    /// Counts rows in the specified table.
    /// </summary>
    public async Task<int> CountAsync(string tableName, CancellationToken cancellationToken = default)
    {
        if (!Regex.IsMatch(tableName, @"^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            throw new ArgumentException("The table name must be a simple SQL identifier.", nameof(tableName));
        }

        await using var command = CreateCommand($"SELECT COUNT(*) FROM {tableName}");
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }

    /// <summary>
    /// Begins one repository-owned transaction.
    /// </summary>
    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (activeTransaction is not null)
        {
            throw new InvalidOperationException($"A transaction is already active on {GetType().Name}.");
        }

        var connection = OpenConnection();

        try
        {
            activeConnection = connection;
            activeTransaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        }
        catch
        {
            activeConnection = null;
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Commits the active repository-owned transaction.
    /// </summary>
    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = activeTransaction ?? throw new InvalidOperationException($"No active transaction exists on {GetType().Name}.");

        try
        {
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await DisposeActiveTransactionAsync();
        }
    }

    /// <summary>
    /// Rolls back the active repository-owned transaction.
    /// </summary>
    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = activeTransaction ?? throw new InvalidOperationException($"No active transaction exists on {GetType().Name}.");

        try
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        finally
        {
            await DisposeActiveTransactionAsync();
        }
    }

    /// <summary>
    /// Releases the active repository transaction and any connection it owns.
    /// </summary>
    public void Dispose()
    {
        DisposeActiveTransaction();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the active repository transaction and any connection it owns.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await DisposeActiveTransactionAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Creates a disposable command that uses the active repository transaction when one is pending.
    /// </summary>
    protected ConnectionDisposingSqliteCommand CreateCommand()
    {
        var transaction = activeTransaction;
        var command = new ConnectionDisposingSqliteCommand(transaction is not null ? activeConnection ?? throw new InvalidOperationException($"Transaction state on {GetType().Name} is inconsistent.") : OpenConnection(), transaction is null);

        if (transaction is not null)
        {
            command.Transaction = transaction;
        }

        return command;
    }

    /// <summary>
    /// Creates a disposable command that uses the active repository transaction when one is pending.
    /// </summary>
    protected ConnectionDisposingSqliteCommand CreateCommand(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = CreateCommand();

        command.CommandText = sql;

        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private async Task DisposeActiveTransactionAsync()
    {
        var transaction = activeTransaction;
        var connection = activeConnection;
        activeTransaction = null;
        activeConnection = null;

        if (transaction is not null)
        {
            await transaction.DisposeAsync();
        }

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    private void DisposeActiveTransaction()
    {
        var transaction = activeTransaction;
        var connection = activeConnection;
        activeTransaction = null;
        activeConnection = null;

        if (transaction is not null)
        {
            transaction.Dispose();
        }

        if (connection is not null)
        {
            connection.Dispose();
        }
    }

    private static string BuildConnectionString(string databasePath) =>
        $"Data Source={databasePath};Foreign Keys=True;Pooling=False;";
}
