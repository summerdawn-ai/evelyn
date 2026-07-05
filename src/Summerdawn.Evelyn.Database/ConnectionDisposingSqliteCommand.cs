using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Represents a SQLite command that disposes its backing connection if it was created for the command.
/// </summary>
public sealed class ConnectionDisposingSqliteCommand : SqliteCommand
{
    private readonly SqliteConnection connection;
    private readonly bool ownsConnection;

    public ConnectionDisposingSqliteCommand(SqliteConnection connection, bool ownsConnection)
    {
        this.connection = connection;
        this.ownsConnection = ownsConnection;
        Connection = connection;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing && ownsConnection)
        {
            connection.Dispose();
        }
    }
}
