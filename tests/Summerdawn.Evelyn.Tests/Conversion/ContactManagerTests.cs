using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Conversion;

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
        Assert.Equal("Bob Example", result.Contact.DisplayName);
        Assert.Single(contacts);
        Assert.Single(identities);
        Assert.Equal("bob@example.com", identities[0].Value);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithUppercaseEmail_StoresLowercaseIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("Bob.Example@Example.COM", "Bob Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);
        var identity = Assert.Single(await fixture.LoadContactIdentitiesAsync());

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal("bob.example@example.com", identity.Value);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithEmailOnlyParticipant_CreatesEmptyDisplayName()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("bob@example.com", null, null, DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal(string.Empty, result.Contact.DisplayName);
        Assert.Null(result.Contact.GivenName);
        Assert.Null(result.Contact.FamilyName);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithCommaSeparatedDisplayName_SplitsIntoGivenAndFamilyName()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("alice@example.com", "Example, Alice", null, DataSourceKind.CalendarEvent,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal("Example, Alice", result.Contact.DisplayName);
        Assert.Equal("Alice", result.Contact.GivenName);
        Assert.Equal("Example", result.Contact.FamilyName);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithQuotedDisplayName_StripsWrappingQuotes()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("christian@example.com", "'Christian Gloor'", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal("Christian Gloor", result.Contact.DisplayName);
        Assert.Equal("Christian", result.Contact.GivenName);
        Assert.Equal("Gloor", result.Contact.FamilyName);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithMultiCommaLocationLikeDisplayName_LeavesNamesEmpty()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var result = await manager.ResolveOrCreateAsync("venue@example.com", "Zürich, Second Floor, Ambassador House", null, DataSourceKind.CalendarEvent,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal("Zürich, Second Floor, Ambassador House", result.Contact.DisplayName);
        Assert.Null(result.Contact.GivenName);
        Assert.Null(result.Contact.FamilyName);
    }

    [Fact]
    public async Task ResolveOrCreateAsync_WithExistingFirstNameOnlyContact_CreatesAnotherCandidate()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();

        await fixture.SaveContactGraphAsync(
            new ContactEntity
            {
                Id = "contact-christoph-1",
                DisplayName = "Christoph",
                GivenName = "Christoph",
                FamilyName = null,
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
        var result = await manager.ResolveOrCreateAsync(null, "Christoph", null, DataSourceKind.CalendarEvent, DataSourceMethod.Llm);
        var contacts = await fixture.LoadContactsAsync();

        Assert.NotNull(result);
        Assert.True(result.WasCreated);
        Assert.Equal(2, contacts.Count);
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
