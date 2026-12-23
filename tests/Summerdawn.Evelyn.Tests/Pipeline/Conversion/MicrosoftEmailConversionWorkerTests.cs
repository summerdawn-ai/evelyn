using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;


public sealed class MicrosoftEmailConversionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithLaterWindow_PreservesSummaryAndEarlierParticipants()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-bob", "Bob Example", "bob@example.com");
        await seedContext.SaveChangesAsync();

        await using (var setupContext = fixture.CreateDbContext())
        {
            await using var contactManager = new ContactManager(setupContext, CreateIdentityHelper());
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
                    StartedAtUtc = DateTime.ParseAsUtc("2025-01-21T10:00:00Z"),
                    EndedAtUtc = DateTime.ParseAsUtc("2025-01-23T10:00:00Z"),
                    NeedsEnrichment = false,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.EmailConversation("conversation-1", DateTime.ParseAsUtc("2025-01-21T10:00:00Z"), DateTime.ParseAsUtc("2025-01-23T10:00:00Z")),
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
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new MicrosoftEmailConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                EmailMessages =
                [
                    new MicrosoftEmailRecord(
                        "message-1",
                        "conversation-1",
                        "Project update",
                        null,
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        null,
                        null,
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        [new MicrosoftEmailRecord.Participant("To", "Bob Example", "bob@example.com", 0)]),
                ],
            },
            workerContext,
            new MicrosoftEmailConversationSplitter(),
            new MicrosoftEmailConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<MicrosoftEmailConversionWorker>.Instance);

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
        Assert.StartsWith("2025-01-25T10:00:00", persisted.EndedAtUtc?.ToString("O"), StringComparison.Ordinal);
        Assert.Equal(2, persisted.Participations.Count);
        Assert.Contains(persisted.Participations, participant => participant.Id == "p-alice");

        await using var rerunContext = fixture.CreateDbContext();
        await using var rerunContactManager = new ContactManager(rerunContext, CreateIdentityHelper());
        var rerunWorker = new MicrosoftEmailConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                EmailMessages =
                [
                    new MicrosoftEmailRecord(
                        "message-1",
                        "conversation-1",
                        "Project update",
                        null,
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        null,
                        null,
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        [new MicrosoftEmailRecord.Participant("To", "Bob Example", "bob@example.com", 0)]),
                ],
            },
            rerunContext,
            new MicrosoftEmailConversationSplitter(),
            new MicrosoftEmailConversionProcessor(rerunContactManager, CreateFilter()),
            NullLogger<MicrosoftEmailConversionWorker>.Instance);

        var rerunResult = await rerunWorker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), rerunResult);
    }

    [Fact]
    public async Task RunAsync_WithFilteredConversation_SkipsPersistingInteractionAndLeavesExistingRowUntouched()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await seedContext.SaveChangesAsync();

        await using (var setupContext = fixture.CreateDbContext())
        {
            await using var contactManager = new ContactManager(setupContext, CreateIdentityHelper());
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
                    StartedAtUtc = DateTime.ParseAsUtc("2025-01-21T10:00:00Z"),
                    EndedAtUtc = DateTime.ParseAsUtc("2025-01-23T10:00:00Z"),
                    NeedsEnrichment = true,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.EmailConversation("conversation-1", DateTime.ParseAsUtc("2025-01-21T10:00:00Z"), DateTime.ParseAsUtc("2025-01-23T10:00:00Z")),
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
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new MicrosoftEmailConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                EmailMessages =
                [
                    new MicrosoftEmailRecord(
                        "message-1",
                        "conversation-1",
                        "Forward to alias",
                        null,
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        "Björn Jarisch",
                        "maverick@elemental.ch",
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        null,
                        null,
                        DateTime.ParseAsUtc("2025-01-25T10:00:00Z"),
                        [new MicrosoftEmailRecord.Participant("To", "Björn Jarisch", "me@singularitopian.com", 0)]),
                ],
            },
            workerContext,
            new MicrosoftEmailConversationSplitter(),
            new MicrosoftEmailConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<MicrosoftEmailConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Interactions
            .Include(interaction => interaction.Participations)
            .SingleAsync();
        Assert.False(persisted.IsIrrelevant);
        Assert.True(persisted.NeedsEnrichment);
        Assert.Equal("Existing thread", persisted.Title);
        Assert.Equal("Keep deterministic text.", persisted.Description);
        Assert.Equal("seed", persisted.SourceEvidence);
        Assert.Single(persisted.Participations);
    }

    private static IInteractionFilter CreateFilter() => new InteractionFilter(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserIdentityDefinition
                    {
                        EmailAddresses =
                        [
                            "maverick@elemental.ch",
                            "me@singularitopian.com",
                        ],
                        Names = ["Björn%"],
                    },
                })));

    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions()));
}
