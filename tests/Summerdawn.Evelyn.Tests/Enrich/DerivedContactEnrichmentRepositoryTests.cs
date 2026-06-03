using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Enrich;

public sealed class DerivedContactEnrichmentRepositoryTests
{
    [Fact]
    public async Task SaveContactEnrichmentAsync_PersistsSummaryAndTopics()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        ContactRecord contact = new(
            "contact-1",
            "Provisional",
            "OutlookContact",
            "Alice Example",
            "Alice",
            "Example",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "2025-01-01T00:00:00Z",
            "2025-01-01T00:00:00Z");
        await fixture.Repository.AddContactGraphAsync(contact, []);

        await fixture.Repository.SaveContactEnrichmentAsync(
            "contact-1",
            "Founder focused on applied AI tooling.",
            ["AI", "Developer Tools"],
            DateTimeOffset.Parse("2025-01-02T00:00:00Z"),
            CancellationToken.None);

        var contactRows =
            await fixture.Repository.ExecuteQueryAsync("SELECT Summary FROM Contact WHERE Id = 'contact-1';");
        var attributeRows =
            await fixture.Repository.ExecuteQueryAsync(
                "SELECT Type, Value FROM ContactAttribute WHERE ContactId = 'contact-1' ORDER BY Type, Value;");

        Assert.Equal("Founder focused on applied AI tooling.", contactRows.Single()["Summary"]);
        Assert.Contains(attributeRows, row => Equals(row["Type"], "Topic") && Equals(row["Value"], "AI"));
        Assert.Contains(attributeRows, row => Equals(row["Type"], "Topic") && Equals(row["Value"], "Developer Tools"));
        Assert.Contains(attributeRows, row => Equals(row["Type"], "LlmEnriched"));
    }

    private sealed class DerivedDatabaseFixture : IAsyncDisposable
    {
        private readonly string directoryPath;

        private DerivedDatabaseFixture(string directoryPath, SqliteEvelynDerivedRepository repository)
        {
            this.directoryPath = directoryPath;
            Repository = repository;
        }

        public SqliteEvelynDerivedRepository Repository { get; }

        public static async Task<DerivedDatabaseFixture> CreateAsync()
        {
            string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
            string databasePath = Path.Combine(directoryPath, "derived.db");
            var repository = new SqliteEvelynDerivedRepository(databasePath, NullLogger<SqliteEvelynDerivedRepository>.Instance);
            await repository.CreateAsync();
            await repository.MigrateAsync();
            return new DerivedDatabaseFixture(directoryPath, repository);
        }

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
