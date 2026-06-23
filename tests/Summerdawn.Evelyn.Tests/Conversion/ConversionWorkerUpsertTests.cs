using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class ConversionWorkerUpsertTests
{
    [Fact]
    public async Task ContactWorker_WithChangedSourceVersion_UpdatesContactAndPreservesRefinementFields()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        var existingContact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            Summary = "Keep this summary.",
            History = "Keep this history.",
            Relationship = ContactRelationship.Personal,
            RelationshipStrength = RelationshipStrength.Strong,
            NeedsEnrichment = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.OutlookContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.Contact("outlook-1"),
            SourceVersion = "old-change-key",
            Identities =
            [
                new ContactIdentityEntity
                {
                    Id = "identity-outlook",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.OutlookContactId,
                    Value = "outlook-1",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.OutlookContact,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.OutlookContactIdentity("outlook-1"),
                    SourceVersion = "old-change-key",
                },
                new ContactIdentityEntity
                {
                    Id = "identity-email-old",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.EmailAddress,
                    Value = "old@example.com",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.OutlookContact,
                    SourceConfidence = 0.95,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.OutlookEmailIdentity("outlook-1", "old@example.com"),
                    SourceVersion = "old-change-key",
                },
            ],
            Notes =
            [
                new ContactNoteEntity
                {
                    Id = "note-old",
                    ContactId = "contact-1",
                    Type = NoteType.ImportedNote,
                    Text = "Old note",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.OutlookContact,
                },
            ],
        };

        await seedContext.Contacts.AddAsync(existingContact);
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var rawRepository = new FakeRawRepository
        {
            Contacts =
            [
                new ContactRecord("outlook-1", "Alice Updated", "Alice", "Updated", "Updated Co", "Director", "New imported note", null, null, null,
                    "[\"new@example.com\"]", null, "new-change-key", "2024-01-01T00:00:00Z", "2025-02-01T00:00:00Z"),
            ],
        };
        var worker = new ContactConversionWorker(rawRepository, workerContext, new ContactConversionProcessor(), NullLogger<ContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .Include(contact => contact.Notes)
            .SingleAsync();
        Assert.Equal("Alice Updated", persisted.DisplayName);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Equal("Keep this history.", persisted.History);
        Assert.True(persisted.NeedsEnrichment);
        Assert.Equal("new-change-key", persisted.SourceVersion);
        Assert.Single(persisted.Notes);
        Assert.Equal("New imported note", persisted.Notes.Single().Text);
        Assert.Equal("new@example.com", Assert.Single(persisted.Identities, identity => identity.Type == ContactIdentityType.EmailAddress).Value);
    }

    [Fact]
    public async Task ContactWorker_WithoutIncomingChangeKey_UpdatesAndClearsStoredSourceVersion()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        var existingContact = new ContactEntity
        {
            Id = "contact-1",
            DisplayName = "Alice Example",
            Summary = "Keep this summary.",
            NeedsEnrichment = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.OutlookContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.Contact("outlook-1"),
            SourceVersion = "old-change-key",
            Identities =
            [
                new ContactIdentityEntity
                {
                    Id = "identity-outlook",
                    ContactId = "contact-1",
                    DisplayName = "Alice Example",
                    Type = ContactIdentityType.OutlookContactId,
                    Value = "outlook-1",
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.OutlookContact,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.OutlookContactIdentity("outlook-1"),
                    SourceVersion = "old-change-key",
                },
            ],
        };

        await seedContext.Contacts.AddAsync(existingContact);
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var rawRepository = new FakeRawRepository
        {
            Contacts =
            [
                new ContactRecord("outlook-1", "Alice Updated", "Alice", "Updated", null, null, null, null, null, null,
                    "[\"alice.updated@example.com\"]", null, null, "2024-01-01T00:00:00Z", "2025-02-01T00:00:00Z"),
            ],
        };
        var worker = new ContactConversionWorker(rawRepository, workerContext, new ContactConversionProcessor(), NullLogger<ContactConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Contacts
            .Include(contact => contact.Identities)
            .SingleAsync();
        Assert.Equal("Alice Updated", persisted.DisplayName);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Null(persisted.SourceVersion);
        Assert.All(persisted.Identities, identity => Assert.Null(identity.SourceVersion));
    }

    [Fact]
    public async Task LinkedInConnectionWorker_WithExistingLegacyIdentity_BackfillsSourceReference()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-linkedin",
                DisplayName = "Alice Example",
                Type = ContactIdentityType.LinkedInProfileUrl,
                Value = "https://www.linkedin.com/in/alice/",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConnection,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var rawRepository = new FakeRawRepository
        {
            LinkedInConnections =
            [
                new LinkedInConnectionRecord("https://www.linkedin.com/in/alice/", "Alice", "Example", "Alice Example", "Example Co", "Founder", "2025-01-01", null),
            ],
        };
        var worker = new LinkedInConnectionConversionWorker(rawRepository, workerContext, new LinkedInConnectionConversionProcessor(),
            NullLogger<LinkedInConnectionConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.ContactIdentities.SingleAsync();
        Assert.Equal(SourceReferenceCodec.LinkedInConnection("https://www.linkedin.com/in/alice/"), persisted.SourceReference);
    }

    [Fact]
    public async Task CalendarEventWorker_WithChangedSourceVersion_ReplacesDeterministicParticipationsAndPreservesSummary()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-bob", "Bob Example", "bob@example.com");
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-cara", "Cara Example", "cara@example.com");
        await seedContext.SaveChangesAsync();

        await using (var identityContext = fixture.CreateDbContext())
        {
            await using var contactManager = new ContactManager(identityContext);
            var aliceParticipant = await contactManager.GetOrCreateInteractionParticipantIdentityAsync("alice@example.com", "Alice Example",
                DataSourceKind.CalendarEvent, DataSourceMethod.Deterministic);
            var bobParticipant = await contactManager.GetOrCreateInteractionParticipantIdentityAsync("bob@example.com", "Bob Example",
                DataSourceKind.CalendarEvent, DataSourceMethod.Deterministic);
            var mentionIdentity = await contactManager.GetOrCreateInteractionMentionIdentityAsync("interaction-1", "Mentioned Person", null,
                DataSourceKind.CalendarEvent, DataSourceMethod.Llm);

            await using var interactionContext = fixture.CreateDbContext();
            await interactionContext.Interactions.AddAsync(
                new InteractionEntity
                {
                    Id = "interaction-1",
                    Type = InteractionType.CalendarEvent,
                    Title = "Old title",
                    Description = "Old description",
                    Summary = "Keep this summary.",
                    StartedAtUtc = "2025-02-01T12:00:00Z",
                    EndedAtUtc = "2025-02-01T13:00:00Z",
                    NeedsEnrichment = false,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.CalendarEvent,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.CalendarEvent("event-1"),
                    SourceVersion = "old-version",
                    Participations =
                    [
                        new ParticipationEntity
                        {
                            Id = "p-deterministic-old",
                            InteractionId = "interaction-1",
                            ContactIdentityId = bobParticipant!.Id,
                            SourceMethod = DataSourceMethod.Deterministic,
                            SourceKind = DataSourceKind.CalendarEvent,
                        },
                        new ParticipationEntity
                        {
                            Id = "p-llm",
                            InteractionId = "interaction-1",
                            ContactIdentityId = mentionIdentity!.Id,
                            SourceMethod = DataSourceMethod.Llm,
                            SourceKind = DataSourceKind.CalendarEvent,
                        },
                    ],
                });
            await interactionContext.SaveChangesAsync();
        }

        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext);
        var worker = new CalendarEventConversionWorker(
            new FakeRawRepository
            {
                CalendarEvents =
                [
                    new CalendarEventRecord("event-1", "Lunch with Cara", null, null, null, "Alice Example", "alice@example.com", "2025-02-01T12:00:00Z",
                        "2025-02-01T14:00:00Z", false, false, null, "new-version", "2025-02-01T11:00:00Z", "2025-02-01T11:30:00Z",
                        [new CalendarEventRecord.Attendee("Required", "Cara Example", "cara@example.com", null, null, 0)]),
                ],
            },
            workerContext,
            new CalendarEventConversionProcessor(workerContactManager),
            NullLogger<CalendarEventConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Interactions
            .Include(interaction => interaction.Participations)
            .SingleAsync();
        Assert.Equal("Lunch with Cara", persisted.Title);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.True(persisted.NeedsEnrichment);
        Assert.NotEqual("old-version", persisted.SourceVersion);
        Assert.False(string.IsNullOrWhiteSpace(persisted.SourceVersion));
        Assert.Contains(persisted.Participations, participation => participation.SourceMethod == DataSourceMethod.Llm);
        Assert.DoesNotContain(persisted.Participations, participation => participation.Id == "p-deterministic-old");
        Assert.Equal(3, persisted.Participations.Count);
    }

    [Fact]
    public async Task CalendarEventWorker_WithoutIncomingChangeKey_UpdatesAndClearsStoredSourceVersion()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await seedContext.SaveChangesAsync();

        await using (var setupContext = fixture.CreateDbContext())
        {
            await setupContext.Interactions.AddAsync(
                new InteractionEntity
                {
                    Id = "interaction-1",
                    Type = InteractionType.CalendarEvent,
                    Title = "Old title",
                    Summary = "Keep this summary.",
                    StartedAtUtc = "2025-02-01T12:00:00Z",
                    EndedAtUtc = "2025-02-01T13:00:00Z",
                    NeedsEnrichment = false,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.CalendarEvent,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.CalendarEvent("event-1"),
                    SourceVersion = "old-version",
                });
            await setupContext.SaveChangesAsync();
        }

        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext);
        var worker = new CalendarEventConversionWorker(
            new FakeRawRepository
            {
                CalendarEvents =
                [
                    new CalendarEventRecord("event-1", "Updated title", null, null, null, "Alice Example", "alice@example.com", "2025-02-01T12:00:00Z",
                        "2025-02-01T14:00:00Z", false, false, null, null, "2025-02-01T11:00:00Z", "2025-02-01T11:30:00Z", []),
                ],
            },
            workerContext,
            new CalendarEventConversionProcessor(workerContactManager),
            NullLogger<CalendarEventConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Interactions.SingleAsync();
        Assert.Equal("Updated title", persisted.Title);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Null(persisted.SourceVersion);
    }

    [Fact]
    public async Task EmailConversationWorker_WithLaterWindow_ExtendsExistingInteractionAndKeepsSummary()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await SeedContactWithEmailIdentityAsync(seedContext, "contact-bob", "Bob Example", "bob@example.com");
        await seedContext.SaveChangesAsync();

        await using (var setupContext = fixture.CreateDbContext())
        {
            await using var contactManager = new ContactManager(setupContext);
            var aliceParticipant = await contactManager.GetOrCreateInteractionParticipantIdentityAsync("alice@example.com", "Alice Example",
                DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);

            await using var interactionContext = fixture.CreateDbContext();
            await interactionContext.Interactions.AddAsync(
                new InteractionEntity
                {
                    Id = "interaction-1",
                    Type = InteractionType.EmailConversation,
                    Title = "Existing thread",
                    Description = "Keep deterministic text.",
                    Summary = "Keep this summary.",
                    StartedAtUtc = "2025-01-21T10:00:00Z",
                    EndedAtUtc = "2025-01-23T10:00:00Z",
                    NeedsEnrichment = false,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.EmailConversation("conversation-1", "2025-01-21T10:00:00Z", "2025-01-23T10:00:00Z"),
                    Participations =
                    [
                        new ParticipationEntity
                        {
                            Id = "p-alice",
                            InteractionId = "interaction-1",
                            ContactIdentityId = aliceParticipant!.Id,
                            SourceMethod = DataSourceMethod.Deterministic,
                            SourceKind = DataSourceKind.EmailConversation,
                        },
                    ],
                });
            await interactionContext.SaveChangesAsync();
        }

        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext);
        var worker = new EmailConversationConversionWorker(
            new FakeRawRepository
            {
                EmailMessages =
                [
                    new EmailMessageRecord(
                        "message-1",
                        "conversation-1",
                        "Project update",
                        null,
                        null,
                        null,
                        "Alice Example",
                        "alice@example.com",
                        "Alice Example",
                        "alice@example.com",
                        "2025-01-25T10:00:00Z",
                        null,
                        null,
                        "2025-01-25T10:00:00Z",
                        [new EmailMessageRecord.Participant("To", "Bob Example", "bob@example.com", 0)]),
                ],
            },
            workerContext,
            new EmailConversationSplitter(),
            new EmailConversationConversionProcessor(workerContactManager),
            NullLogger<EmailConversationConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Interactions
            .Include(interaction => interaction.Participations)
            .SingleAsync();
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Equal("Project update", persisted.Title);
        Assert.Contains("1 message", persisted.Description, StringComparison.Ordinal);
        Assert.True(persisted.NeedsEnrichment);
        Assert.StartsWith("ConversationId=conversation-1;First=2025-01-21T10:00:00", persisted.SourceReference, StringComparison.Ordinal);
        Assert.Contains(";Last=2025-01-25T10:00:00", persisted.SourceReference, StringComparison.Ordinal);
        Assert.StartsWith("2025-01-25T10:00:00", persisted.EndedAtUtc, StringComparison.Ordinal);
        Assert.Equal(2, persisted.Participations.Count);

        await using var rerunContext = fixture.CreateDbContext();
        await using var rerunContactManager = new ContactManager(rerunContext);
        var rerunWorker = new EmailConversationConversionWorker(
            new FakeRawRepository
            {
                EmailMessages =
                [
                    new EmailMessageRecord(
                        "message-1",
                        "conversation-1",
                        "Project update",
                        null,
                        null,
                        null,
                        "Alice Example",
                        "alice@example.com",
                        "Alice Example",
                        "alice@example.com",
                        "2025-01-25T10:00:00Z",
                        null,
                        null,
                        "2025-01-25T10:00:00Z",
                        [new EmailMessageRecord.Participant("To", "Bob Example", "bob@example.com", 0)]),
                ],
            },
            rerunContext,
            new EmailConversationSplitter(),
            new EmailConversationConversionProcessor(rerunContactManager),
            NullLogger<EmailConversationConversionWorker>.Instance);

        var rerunResult = await rerunWorker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), rerunResult);
    }

    [Fact]
    public async Task LinkedInConversationWorker_WithExactExistingWindow_SkipsDuplicateRerun()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.Interactions.AddAsync(
            new InteractionEntity
            {
                Id = "interaction-1",
                Type = InteractionType.LinkedInConversation,
                Title = "Existing LinkedIn thread",
                Description = "seed",
                StartedAtUtc = "2025-01-01T10:00:00Z",
                EndedAtUtc = "2025-01-01T10:00:00Z",
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConversation,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = SourceReferenceCodec.LinkedInConversation("conversation-1", "2025-01-01T10:00:00Z", "2025-01-01T10:00:00Z"),
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext);
        var worker = new LinkedInConversationConversionWorker(
            new FakeRawRepository
            {
                LinkedInMessages =
                [
                    new LinkedInMessageRecord(1, "conversation-1", "2025-01-01T10:00:00Z", "Hello", "Hello", null, "Alice Example", "Bob Example", null, null, "Hi"),
                ],
            },
            workerContext,
            new LinkedInConversationSplitter(),
            new LinkedInConversationConversionProcessor(workerContactManager),
            NullLogger<LinkedInConversationConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        Assert.Equal(1, await verifyContext.Interactions.CountAsync());
    }

    [Fact]
    public async Task LinkedInConnectionWorker_WithCaseDistinctUrls_CreatesSeparateIdentities()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.ContactIdentities.AddAsync(
            new ContactIdentityEntity
            {
                Id = "identity-linkedin-upper",
                DisplayName = "Alice Example",
                Type = ContactIdentityType.LinkedInProfileUrl,
                Value = "https://www.linkedin.com/in/Alice/",
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConnection,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = SourceReferenceCodec.LinkedInConnection("https://www.linkedin.com/in/Alice/"),
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        var worker = new LinkedInConnectionConversionWorker(
            new FakeRawRepository
            {
                LinkedInConnections =
                [
                    new LinkedInConnectionRecord("https://www.linkedin.com/in/alice/", "Alice", "Example", "Alice Example", "Example Co", "Founder",
                        "2025-01-01", null),
                ],
            },
            workerContext,
            new LinkedInConnectionConversionProcessor(),
            NullLogger<LinkedInConnectionConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        Assert.Equal(2, await verifyContext.ContactIdentities.CountAsync());
    }

    private static async Task SeedContactWithEmailIdentityAsync(EvelynDerivedDbContext dbContext, string contactId, string displayName, string emailAddress)
    {
        await dbContext.Contacts.AddAsync(
            new ContactEntity
            {
                Id = contactId,
                DisplayName = displayName,
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                Identities =
                [
                    new ContactIdentityEntity
                    {
                        Id = $"identity-{contactId}",
                        ContactId = contactId,
                        DisplayName = displayName,
                        Type = ContactIdentityType.EmailAddress,
                        Value = emailAddress,
                        SourceMethod = DataSourceMethod.Deterministic,
                        SourceKind = DataSourceKind.OutlookContact,
                        SourceConfidence = 1.0,
                        SourceEvidence = "seed",
                    },
                ],
            });
    }

    private sealed class FakeRawRepository : IEvelynRawRepository
    {
        public IReadOnlyList<ContactRecord> Contacts { get; init; } = [];

        public IReadOnlyList<LinkedInConnectionRecord> LinkedInConnections { get; init; } = [];

        public IReadOnlyList<EmailMessageRecord> EmailMessages { get; init; } = [];

        public IReadOnlyList<LinkedInMessageRecord> LinkedInMessages { get; init; } = [];

        public IReadOnlyList<CalendarEventRecord> CalendarEvents { get; init; } = [];

        public SqliteConnection OpenConnection() => throw new NotSupportedException();

        public Task CreateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task MigrateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContactRecord>> LoadContactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Contacts);

        public Task<IReadOnlyList<LinkedInConnectionRecord>> LoadLinkedInConnectionsAsync(CancellationToken cancellationToken = default) => Task.FromResult(LinkedInConnections);

        public Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(CancellationToken cancellationToken = default) => Task.FromResult(EmailMessages);

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(CancellationToken cancellationToken = default) => Task.FromResult(LinkedInMessages);

        public Task<IReadOnlyList<CalendarEventRecord>> LoadCalendarEventsAsync(CancellationToken cancellationToken = default) => Task.FromResult(CalendarEvents);

        public Task<IReadOnlyList<EmailMessageRecord>> LoadEmailMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<LinkedInMessageRecord>> LoadLinkedInMessagesAsync(string conversationId, string? firstUtc, string? lastUtc, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CalendarEventRecord?> LoadCalendarEventAsync(string eventId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ContactRecord?> LoadContactAsync(string contactId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<LinkedInConnectionRecord?> LoadLinkedInConnectionAsync(string profileUrl, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class DerivedDatabaseFixture(string directoryPath, string databasePath) : IAsyncDisposable
    {
        public EvelynDerivedDbContext CreateDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            return new EvelynDerivedDbContext(optionsBuilder.Options);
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
