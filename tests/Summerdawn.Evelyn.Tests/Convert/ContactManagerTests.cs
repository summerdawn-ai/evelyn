using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactManagerTests
{
    [Fact]
    public async Task ResolveOrCreateAsync_WithExactEmailMatch_ReturnsExistingContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        ContactRecord contact = new(
            "contact-alice",
            DerivedProcessingStates.Provisional,
            "Derived",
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
        ContactIdentityRecord identity = new(
            "identity-alice",
            "contact-alice",
            "EmailAddress",
            "alice@example.com",
            "Derived",
            true,
            1.0,
            "seed",
            "2025-01-01T00:00:00Z");
        await fixture.Repository.AddContactGraphAsync(contact, [identity]);

        await using var manager = new ContactManager(fixture.Repository, new ContactComparer());
        var result = await manager.ResolveOrCreateAsync("alice@example.com", "Alice Example");

        Assert.NotNull(result);
        Assert.False(result.WasCreated);
        Assert.Equal("contact-alice", result.Contact.Id);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithUniqueNormalizedNameAndUnknownEmail_AddsDerivedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        ContactRecord contact = new(
            "contact-alice",
            DerivedProcessingStates.Provisional,
            "Derived",
            "Dr. Alice Example",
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

        await using var manager = new ContactManager(fixture.Repository, new ContactComparer());
        var result = await manager.ResolveOrCreateAsync("alice@newco.example", "Alice Example");
        var identities = await fixture.Repository.LoadContactIdentitiesAsync();

        Assert.NotNull(result);
        Assert.False(result.WasCreated);
        Assert.Contains(identities, identity => identity.ContactId == "contact-alice" && identity.Value == "alice@newco.example");
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithNoMatch_CreatesProvisionalContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.Repository, new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("bob@example.com", "Bob Example");
        var contacts = await fixture.Repository.LoadContactsAsync();
        var identities = await fixture.Repository.LoadContactIdentitiesAsync();

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal(DerivedProcessingStates.Provisional, result.Contact.ProcessingState);
        Assert.Single(contacts);
        Assert.Single(identities);
        Assert.Equal("bob@example.com", identities[0].Value);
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
