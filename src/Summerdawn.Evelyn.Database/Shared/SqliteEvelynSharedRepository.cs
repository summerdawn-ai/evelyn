using Microsoft.Extensions.Logging;

namespace Summerdawn.Evelyn.Database.Shared;

/// <summary>
/// Provides schema creation and LinkedIn profile cache operations for the shared Evelyn SQLite database.
/// </summary>
public sealed class SqliteEvelynSharedRepository(string databasePath, ILogger<SqliteEvelynSharedRepository> logger)
    : SqliteManifestRepository(databasePath), IEvelynSharedRepository
{
    /// <inheritdoc />
    public async Task UpsertLinkedInProfileAsync(
        LinkedInProfileRecord profile,
        CancellationToken cancellationToken = default)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO LinkedInProfile (
                Id,
                LinkedInProfileUrl,
                SourceKind,
                ProfileJson,
                RawResponseJson
            )
            VALUES (
                $id,
                $linkedInProfileUrl,
                $sourceKind,
                $profileJson,
                $rawResponseJson
            )
            ON CONFLICT(LinkedInProfileUrl) DO UPDATE SET
                SourceKind = excluded.SourceKind,
                ProfileJson = excluded.ProfileJson,
                RawResponseJson = excluded.RawResponseJson;
            """;
        command.Parameters.AddWithValue("$id", profile.Id);
        command.Parameters.AddWithValue("$linkedInProfileUrl", profile.LinkedInProfileUrl);
        command.Parameters.AddWithValue("$sourceKind", profile.SourceKind);
        command.Parameters.AddWithValue("$profileJson", profile.ProfileJson);
        command.Parameters.AddWithValue("$rawResponseJson", profile.RawResponseJson);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<LinkedInProfileRecord?> LoadLinkedInProfileAsync(
        string linkedInProfileUrl,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                Id,
                LinkedInProfileUrl,
                SourceKind,
                ProfileJson,
                RawResponseJson
            FROM LinkedInProfile
            WHERE LinkedInProfileUrl = $linkedInProfileUrl;
            """;

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$linkedInProfileUrl", linkedInProfileUrl);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LinkedInProfileRecord(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> LoadCachedLinkedInProfileUrlsAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT LinkedInProfileUrl FROM LinkedInProfile;";

        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var urls = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            urls.Add(reader.GetString(0));
        }

        return urls;
    }
}
