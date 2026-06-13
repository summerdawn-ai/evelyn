using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactManagerTests
{
    [Fact]
    public async Task ResolveOrCreateAsync_WithExactEmailMatch_ReturnsExistingContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        await fixture.SaveContactGraphAsync(
            new ContactEntity
            {
                Id = "contact-alice",
                DisplayName = "Alice Example",
                GivenName = "Alice",
                FamilyName = "Example",
                PrimaryCompany = null,
                PrimaryTitle = null,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                NeedsEnrichment = false,
                NeedsDeduplication = false,
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.EmailConversation,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-alice",
                        ContactId = "contact-alice",
                        Type = ContactIdentityType.EmailAddress,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        IsPrimary = true,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var result = await manager.ResolveOrCreateAsync("alice@example.com", "Alice Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.False(result.WasCreated);
        Assert.Equal("contact-alice", result.Contact.Id);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithUniqueNormalizedNameAndUnknownEmail_AddsDerivedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        await fixture.SaveContactGraphAsync(
            new ContactEntity
            {
                Id = "contact-alice",
                DisplayName = "Dr. Alice Example",
                GivenName = "Alice",
                FamilyName = "Example",
                PrimaryCompany = null,
                PrimaryTitle = null,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                NeedsEnrichment = false,
                NeedsDeduplication = false,
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.EmailConversation,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities = [],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var result = await manager.ResolveOrCreateAsync("alice@newco.example", "Alice Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(result);
        Assert.False(result.WasCreated);
        Assert.Contains(identities, identity => identity.ContactId == "contact-alice" && identity.Value == "alice@newco.example");
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithNoMatch_CreatesContactCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("bob@example.com", "Bob Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);
        var contacts = await fixture.LoadContactsAsync();
        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.True(result.Contact.NeedsDeduplication);
        Assert.False(result.Contact.NeedsEnrichment);
        Assert.False(result.Contact.NeedsRollup);
        Assert.Single(contacts);
        Assert.Single(identities);
        Assert.Equal("bob@example.com", identities[0].Value);
    }

    private sealed class DerivedDatabaseFixture : IAsyncDisposable
    {
        private readonly string directoryPath;
        private readonly string databasePath;

        private DerivedDatabaseFixture(string directoryPath, string databasePath)
        {
            this.directoryPath = directoryPath;
            this.databasePath = databasePath;
        }

        public EvelynDerivedDbContext CreateDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            return new EvelynDerivedDbContext(optionsBuilder.Options);
        }

        public async Task SaveContactGraphAsync(ContactEntity contact)
        {
            await using var dbContext = CreateDbContext();
            await dbContext.Contacts.AddAsync(contact);
            await dbContext.SaveChangesAsync();
        }

        public async Task<List<ContactEntity>> LoadContactsAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Contacts
                .AsNoTracking()
                .OrderBy(contact => contact.Id)
                .ToListAsync();
        }

        public async Task<List<ContactIdentityEntity>> LoadContactIdentitiesAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.ContactIdentities
                .AsNoTracking()
                .OrderBy(identity => identity.ContactId)
                .ThenBy(identity => identity.Type)
                .ThenBy(identity => identity.Value)
                .ToListAsync();
        }

        public static async Task<DerivedDatabaseFixture> CreateAsync()
        {
            string directoryPath = Path.Combine(Path.GetTempPath(), $"evelyn-tests-{Guid.NewGuid():N}");
            string databasePath = Path.Combine(directoryPath, "derived.db");
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
            await dbContext.CreateAsync();
            await dbContext.MigrateAsync();
            return new DerivedDatabaseFixture(directoryPath, databasePath);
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
