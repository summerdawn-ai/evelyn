using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Copies synthetic databases into an isolated working directory. The installed data directory and connectors are never loaded.
/// </summary>
internal sealed class Fixture : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("evelyn-eval-");

    public Dictionary<string, string> Hashes { get; } = [];
    public Dictionary<string, JsonElement> Profiles { get; private set; } = [];

    public async Task<ServiceProvider> PrepareAsync(string source, Scenario.OwnerData? owner, CancellationToken token)
    {
        // Keep SQLite sidecar files out of the source tree and hash the exact copies that tools will query.
        foreach (string name in new[] { "app.db", "raw.db", "derived.db" })
        {
            string path = Path.Combine(directory.FullName, name);
            File.Copy(Path.Combine(source, name), path);
            await using var stream = File.OpenRead(path);
            Hashes[name] = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
        }
        string profiles = Path.Combine(source, "profiles.json");
        if (File.Exists(profiles))
        {
            Profiles = EvaluationFiles.Read<Dictionary<string, JsonElement>>(profiles);
            Hashes["profiles.json"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(profiles)));
        }

        // Build owner context from the scenario alone so local account details cannot enter a synthetic prompt.
        var configuration = new ConfigurationManager { ["Evelyn:DataDirectory"] = directory.FullName };
        AddValues("Names", owner?.Names);
        AddValues("EmailAddresses", owner?.EmailAddresses);
        AddValues("ProfileUrls", owner?.ProfileUrls);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddEvelynServices(configuration);
        return services.BuildServiceProvider(validateScopes: true);

        void AddValues(string key, string[]? values)
        {
            for (int index = 0; index < values?.Length; index++)
            {
                configuration[$"Evelyn:User:{key}:{index}"] = values[index];
            }
        }
    }

    public void Dispose()
    {
        // Read-only tool queries use SQLite pooling. Release only this fixture's pool.
        var options = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory.FullName, "derived.db"), Mode = SqliteOpenMode.ReadOnly };
        using var connection = new SqliteConnection(options.ConnectionString);
        SqliteConnection.ClearPool(connection);
        directory.Delete(recursive: true);
    }
}
