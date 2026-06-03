namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Provides manifest-driven access to the raw Evelyn SQLite database.
/// </summary>
public sealed partial class SqliteEvelynRawRepository(string databasePath)
    : SqliteManifestRepository(databasePath), IEvelynRawRepository
{
}
