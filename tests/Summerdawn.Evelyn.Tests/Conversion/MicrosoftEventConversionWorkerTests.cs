using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;


public sealed class MicrosoftEventConversionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithChangedSourceVersion_ReplacesDeterministicParticipationsAndPreservesSummary()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-bob", "Bob Example", "bob@example.com");
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-cara", "Cara Example", "cara@example.com");
        await seedContext.SaveChangesAsync();

        await using (var identityContext = fixture.CreateDbContext())
        {
            await using var contactManager = new ContactManager(identityContext, CreateIdentityHelper());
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
                    StartedAtUtc = DateTime.ParseAsUtc("2025-02-01T12:00:00Z"),
                    EndedAtUtc = DateTime.ParseAsUtc("2025-02-01T13:00:00Z"),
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
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new MicrosoftEventConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                CalendarEvents =
                [
                    new MicrosoftEventRecord("event-1", "Lunch with Cara", null, null, null, "Alice Example", "alice@example.com", DateTime.ParseAsUtc("2025-02-01T12:00:00Z"),
                        DateTime.ParseAsUtc("2025-02-01T14:00:00Z"), false, false, false, null, "new-version", DateTime.ParseAsUtc("2025-02-01T11:00:00Z"), DateTime.ParseAsUtc("2025-02-01T11:30:00Z"),
                        [new MicrosoftEventRecord.Attendee("Required", "Cara Example", "cara@example.com", null, 0)]),
                ],
            },
            workerContext,
            new MicrosoftEventConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<MicrosoftEventConversionWorker>.Instance);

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
    public async Task RunAsync_WithoutIncomingChangeKey_UpdatesAndClearsStoredSourceVersion()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await ConversionWorkerTestSupport.SeedContactWithEmailIdentityAsync(seedContext, "contact-alice", "Alice Example", "alice@example.com");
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
                    StartedAtUtc = DateTime.ParseAsUtc("2025-02-01T12:00:00Z"),
                    EndedAtUtc = DateTime.ParseAsUtc("2025-02-01T13:00:00Z"),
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
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new MicrosoftEventConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                CalendarEvents =
                [
                    new MicrosoftEventRecord("event-1", "Updated title", null, null, null, "Alice Example", "alice@example.com", DateTime.ParseAsUtc("2025-02-01T12:00:00Z"),
                        DateTime.ParseAsUtc("2025-02-01T14:00:00Z"), false, false, false, null, null, DateTime.ParseAsUtc("2025-02-01T11:00:00Z"), DateTime.ParseAsUtc("2025-02-01T11:30:00Z"), []),
                ],
            },
            workerContext,
            new MicrosoftEventConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<MicrosoftEventConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 0, 1, 0), result);

        await using var verifyContext = fixture.CreateDbContext();
        var persisted = await verifyContext.Interactions.SingleAsync();
        Assert.Equal("Updated title", persisted.Title);
        Assert.Equal("Keep this summary.", persisted.Summary);
        Assert.Null(persisted.SourceVersion);
    }

    private static IInteractionFilter CreateFilter() => new InteractionFilter(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        Names = ["Björn%"],
                        EmailAddresses = ["maverick@elemental.ch"],
                    },
                })));

    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions()));
}
