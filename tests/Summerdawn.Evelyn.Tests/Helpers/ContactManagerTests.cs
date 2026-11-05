using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests;

public sealed class ContactManagerTests
{
    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions()));

    private static IUserIdentityHelper CreateConfiguredIdentityHelper() => new UserIdentityHelper(
        Options.Create(
            new UserIdentityHelperOptions
            {
                User = new UserIdentityDefinition
                {
                    ProfileUrls = ["https://www.linkedin.com/in/singularitopian"],
                },
            }));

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
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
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
                        SourceKind = DataSourceKind.MicrosoftContact,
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
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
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

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "contact-alice")]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithMultipleIdentitiesForValue_InheritsOnlyUnambiguousContact(
        bool differentContacts, string? expectedContactId)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            new ContactEntity
            {
                Id = "contact-alice",
                DisplayName = "Alice Example",
                GivenName = "Alice",
                FamilyName = "Example",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-alice-participant",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "shared@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            },
            new ContactEntity
            {
                Id = "contact-bob",
                DisplayName = "Bob Example",
                GivenName = "Bob",
                FamilyName = "Example",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-bob-participant",
                        DisplayName = "Bob Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        Value = "shared@example.com",
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.EmailConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        if (!differentContacts)
        {
            await using var updateContext = fixture.CreateDbContext();
            var existingIdentity = await updateContext.ContactIdentities.SingleAsync(identity => identity.Id == "identity-bob-participant");
            existingIdentity.ContactId = "contact-alice";
            await updateContext.SaveChangesAsync();
        }

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "shared@example.com",
            "New Participant",
            DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(identity);
        Assert.Equal(expectedContactId, identity.ContactId);
        Assert.Equal(ContactIdentityType.InteractionParticipant, identity.Type);
        var storedIdentity = await fixture.LoadContactIdentityAsync(identity.Id);
        Assert.NotNull(storedIdentity);
        Assert.Equal(expectedContactId, storedIdentity.ContactId);
        Assert.Equal("shared@example.com", storedIdentity.Value);

        var reused = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "shared@example.com", "New Participant", DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);
        Assert.NotNull(reused);
        Assert.Equal(identity.Id, reused.Id);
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
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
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
                        SourceKind = DataSourceKind.MicrosoftContact,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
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
        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());

        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            null,
            "Bob Example",
            DataSourceKind.LinkedInConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Null(identity.ContactId);
        Assert.Equal(ContactIdentityType.InteractionParticipant, identity.Type);
        Assert.Null(identity.Value);
        Assert.Contains("no profile URL available", identity.SourceEvidence);
        Assert.Single(identities);
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithUppercaseEmail_StoresLowercaseIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());

        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "Bob.Example@Example.COM",
            "Bob Example",
            DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(identity);
        Assert.Equal("bob.example@example.com", identity.Value);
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
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-null-alice",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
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
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.MicrosoftContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = "identity-null-alice",
                        ContactId = "contact-alice",
                        DisplayName = "Alice Example",
                        Type = ContactIdentityType.InteractionParticipant,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.LinkedInConversation,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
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
                StartedAtUtc = DateTime.ParseAsUtc("2025-06-18T18:00:00Z"),
                EndedAtUtc = DateTime.ParseAsUtc("2025-06-18T20:00:00Z"),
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
                DisplayName = "Charles Bennett",
                Type = ContactIdentityType.InteractionMention,
                SourceMethod = DataSourceMethod.Llm,
                SourceKind = DataSourceKind.CalendarEvent,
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

        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
        var identity = await manager.GetOrCreateInteractionMentionIdentityAsync(
            "interaction-1",
            "Charles Bennett",
            "mentioned in dinner note",
            DataSourceKind.CalendarEvent,
            DataSourceMethod.Llm);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.NotNull(identity);
        Assert.Equal("identity-mention-charles", identity.Id);
        Assert.Single(identities, candidate => candidate.Type == ContactIdentityType.InteractionMention);
    }

    [Fact]
    public async Task GetOrCreateInteractionMentionIdentityAsync_WithNoExistingMention_CreatesUnresolvedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateIdentityHelper());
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
        Assert.Null(identity.Value);
        Assert.Equal("Charles Bennett", identity.DisplayName);
        Assert.Contains("mentioned in dinner note", identity.SourceEvidence);
        Assert.Single(identities, candidate => candidate.Type == ContactIdentityType.InteractionMention);
    }

    [Fact]
    public async Task GetOrCreateInteractionParticipantIdentityAsync_WithConfiguredProfileUrl_ReturnsNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var manager = new ContactManager(fixture.CreateDbContext(), CreateConfiguredIdentityHelper());

        var identity = await manager.GetOrCreateInteractionParticipantIdentityAsync(
            "https://www.linkedin.com/in/singularitopian",
            "Björn Jarisch",
            DataSourceKind.LinkedInConversation,
            DataSourceMethod.Deterministic);

        var identities = await fixture.LoadContactIdentitiesAsync();

        Assert.Null(identity);
        Assert.Empty(identities);
    }

}
