using DotMake.CommandLine;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Server.Commands;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class CleanupCommandTests
{
    [Theory]
    [InlineData(null, 24)]
    [InlineData("PT12H", 12)]
    public void GetRepeatInterval_WhenRepeating_UsesDailyDefaultOrExplicitInterval(string? interval, int hours)
    {
        var command = new CleanupCommand { Interval = interval };

        Assert.Equal(TimeSpan.FromHours(hours), command.GetRepeatInterval());
    }

    [Theory]
    [InlineData(5, 1, 1, "--once")]
    [InlineData(3, 0, 1, "--force", "--connector", "Microsoft")]
    [InlineData(2, 1, 0, "--force", "--connector", "LinkedIn")]
    public async Task RunAsync_WithoutCredentials_ProcessesOnlySelectedResourcesOnce(int runs, int contacts, int connections, params string[] arguments)
    {
        string directory = Directory.CreateDirectory($"evelyn-cleanup-{Guid.NewGuid():N}").FullName;
        try
        {
            var init = new InitCommandHandler(NullLogger<InitCommandHandler>.Instance);
            await init.InitializeAsync(directory, CancellationToken.None);
            string settings = Path.Combine(directory, "appsettings.json");
            // Environment overrides must never redirect a destructive test to another data directory.
            await using var provider = ServiceProviderFactory.Build([settings], noDefaultSettings: true, verbose: false);
            Assert.Equal(directory, provider.GetRequiredService<IConfiguration>()["Evelyn:DataDirectory"]);
            string path = Path.Combine(directory, "raw.db");
            await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO MicrosoftContact (ContactId, RunReference, RawJson) VALUES ('contact', 'missing', '{}');
                    INSERT INTO LinkedInConnection (ProfileUrl, RunReference, RawJson) VALUES ('profile', 'missing', '{}');
                    """;
                await command.ExecuteNonQueryAsync();
            }

            int exitCode = await Cli.RunAsync<RootCommand>(["cleanup", .. arguments, "--settings", settings, "--no-default-settings"])
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(0, exitCode);
            await using var raw = new SqliteEvelynRawRepository(path);
            Assert.Equal(runs, await raw.CountAsync("Run"));
            Assert.Equal(contacts, await raw.CountAsync("MicrosoftContact"));
            Assert.Equal(connections, await raw.CountAsync("LinkedInConnection"));
        }
        finally
        {
            // Release only this test's read-only pool before deleting the database on Windows.
            using var derived = new SqliteConnection($"Data Source={Path.Combine(directory, "derived.db")};Mode=ReadOnly");
            SqliteConnection.ClearPool(derived);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("--force", "--interval", "PT24H")]
    [InlineData("--force", "--interval", "PT1H")]
    [InlineData("--once", "--interval", "PT1H")]
    [InlineData("--connector", "Unknown", "--once")]
    public async Task RunAsync_WithInvalidOptions_RejectsCommandBeforeLoadingSettings(params string[] arguments)
    {
        using var error = new StringWriter();
        int exitCode = await Cli.RunAsync<RootCommand>(["cleanup", .. arguments, "--settings", $"{Guid.NewGuid():N}.json"],
            new CliSettings { Output = TextWriter.Null, Error = error, Theme = CliTheme.NoColor });

        Assert.Equal(1, exitCode);
        Assert.Contains(arguments, argument => error.ToString().Contains(argument, StringComparison.Ordinal));
    }
}
