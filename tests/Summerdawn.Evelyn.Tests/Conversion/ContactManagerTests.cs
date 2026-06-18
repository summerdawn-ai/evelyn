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

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithExistingMatchingParticipantIdentity_ReusesIt()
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
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-alice-email",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.EmailAddress,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.OutlookContact,
                        NeedsDeduplication = false,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                    new ContactIdentityEntity
                    {
                        Id = "identity-alice-participant",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        NeedsDeduplication = false,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "Alice@Example.com",
            "Alice Example",
            DataSourceKind.CalendarEvent,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal("identity-alice-participant", identity.Id);
        Assert.Equal(2, identities.Count);
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithSameEmailAndDifferentDisplayName_CreatesSiblingIdentity()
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
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-alice-email",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.EmailAddress,
                        Value = "alice@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.OutlookContact,
                        NeedsDeduplication = false,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "alice@example.com",
            "Alice Maiden",
            DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal("contact-alice", identity.ContactId);
        Assert.Equal(ContactIdentityType.InteractionParticipant, identity.Type);
        Assert.Equal("Alice Maiden", identity.DisplayName);
        Assert.Equal(2, identities.Count);
        Assert.Contains(identities, candidate => candidate.Type == ContactIdentityType.InteractionParticipant && candidate.DisplayName == "Alice Maiden");
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithNoExistingNullValue_CreatesUnresolvedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            null,
            "Bob Example",
            DataSourceKind.LinkedInConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Null(identity.ContactId);
        Assert.True(identity.NeedsDeduplication);
        Assert.Equal(ContactIdentityType.InteractionParticipant, identity.Type);
        Assert.Null(identity.Value);
        Assert.Contains("no profile URL available", identity.SourceEvidence);
        Assert.Single(identities);
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithNullValueAndSameDisplayName_ReusesExistingIdentity()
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
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-null-alice",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = null,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConversation,
                        NeedsDeduplication = false,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            null,
            "Alice Example",
            DataSourceKind.LinkedInConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal("identity-null-alice", identity.Id);
        Assert.Single(identities);
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithNullValueAndDifferentDisplayName_CreatesSeparateIdentity()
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
                NeedsRollup = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Notes = [],
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-null-alice",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = null,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConversation,
                        NeedsDeduplication = false,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            null,
            "Alice Maiden",
            DataSourceKind.LinkedInConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.NotEqual("identity-null-alice", identity.Id);
        Assert.Null(identity.ContactId);
        Assert.Null(identity.Value);
        Assert.Equal("Alice Maiden", identity.DisplayName);
        Assert.Equal(2, identities.Count);
    }

    [Fact]
    public async Task GetOrCreateInteractionMentionIdentityAsync_WithExistingMatchingMentionOnSameInteraction_ReusesIt()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();

        await dbContext.Interactions.AddAsync(
            new InteractionEntity
            {
                Id = "interaction-1",
                Type = InteractionType.CalendarEvent,
                Title = "Dinner",
                Description = "Dinner with Charles",
                Summary = null,
                IsConfidential = false,
                IsIrrelevant = false,
                StartedAtUtc = "2025-06-18T18:00:00Z",
                EndedAtUtc = "2025-06-18T20:00:00Z",
                NeedsEnrichment = true,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.CalendarEvent,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = "EventId=1",
            });

        await dbContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-mention-charles",
                ContactId = null,
                DisplayName = "Charles Bennett",
                Type = ContactIdentityType.InteractionMention,
                Value = null,
                SourceMethod = DataSourceMethod.Llm,
                SourceKind = DataSourceKind.CalendarEvent,
                NeedsDeduplication = true,
                SourceConfidence = 0.6,
                SourceEvidence = "seed",
            });

        await dbContext.Participations.AddAsync(
            new ParticipationEntity
            {
                Id = "participation-mention-charles",
                InteractionId = "interaction-1",
                ContactIdentityId = "identity-mention-charles",
                SourceMethod = DataSourceMethod.Llm,
                SourceKind = DataSourceKind.CalendarEvent,
                SourceConfidence = 0.6,
                SourceEvidence = "seed",
            });

        await dbContext.SaveChangesAsync();

        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());
        var identity = await manager.GetOrCreateInteractionMentionIdentityAsync(
            "interaction-1",
            "Charles Bennett",
            "mentioned in dinner note",
            DataSourceKind.CalendarEvent,
            DataSourceMethod.Llm);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal("identity-mention-charles", identity.Id);
        Assert.Single(identities.Where(candidate => candidate.Type == ContactIdentityType.InteractionMention));
    }

    [Fact]
    public async Task GetOrCreateInteractionMentionIdentityAsync_WithNoExistingMention_CreatesUnresolvedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), new ContactComparer());

        var identity = await manager.GetOrCreateInteractionMentionIdentityAsync(
            "interaction-1",
            "Charles Bennett",
            "mentioned in dinner note",
            DataSourceKind.CalendarEvent,
            DataSourceMethod.Llm);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal(ContactIdentityType.InteractionMention, identity.Type);
        Assert.Null(identity.ContactId);
        Assert.True(identity.NeedsDeduplication);
        Assert.Null(identity.Value);
        Assert.Equal("Charles Bennett", identity.DisplayName);
        Assert.Contains("mentioned in dinner note", identity.SourceEvidence);
        Assert.Single(identities.Where(candidate => candidate.Type == ContactIdentityType.InteractionMention));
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
