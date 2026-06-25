using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Tests.Refinement;

public sealed class ContactAttributionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithEarlierIdentity_SkipsWithoutCallingAgentAndClearsStaleInference()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example"),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example",
                "2026-06-20T00:00:00Z"),
            CreateIdentity("identity-outlook", "contact-1", ContactIdentityType.OutlookContactId, "outlook-1", "2026-06-10T00:00:00Z"),
            CreateInteraction("event-1", InteractionType.CalendarEvent, "AI Meetup", "2026-06-19T18:00:00Z"),
            CreateParticipation("stale-1", "identity-linkedin", "event-1", DataSourceMethod.Llm, DataSourceKind.LinkedInConnection));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactAttributionWorker(
            dbContext,
            new FakeContactAttributionProcessor(_ =>
            {
                agentCalled = true;
                return new ContactAttributionDecision("event-1", 0.8, "Should not run");
            }),
            NullLogger<ContactAttributionWorker>.Instance);

        var result = await worker.RunAsync("contact-1");

        Assert.False(agentCalled);
        Assert.Equal(ContactAttributionWorker.ContactAttributionWorkStatus.Skipped, result.Status);
        Assert.Empty(await fixture.LoadParticipationsAsync());
    }

    [Fact]
    public async Task RunAsync_WithEarlierInteraction_SkipsWithoutCallingAgent()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example"),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example",
                "2026-06-20T00:00:00Z"),
            CreateInteraction("interaction-1", InteractionType.EmailConversation, "Intro email", "2026-06-15T09:00:00Z"),
            CreateParticipation("participation-1", "identity-linkedin", "interaction-1"),
            CreateInteraction("event-1", InteractionType.CalendarEvent, "AI Meetup", "2026-06-19T18:00:00Z"));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactAttributionWorker(
            dbContext,
            new FakeContactAttributionProcessor(_ =>
            {
                agentCalled = true;
                return new ContactAttributionDecision("event-1", 0.8, "Should not run");
            }),
            NullLogger<ContactAttributionWorker>.Instance);

        var result = await worker.RunAsync("contact-1");

        Assert.False(agentCalled);
        Assert.Equal(ContactAttributionWorker.ContactAttributionWorkStatus.Skipped, result.Status);
        Assert.Single(await fixture.LoadParticipationsAsync());
    }

    [Fact]
    public async Task RunAsync_WithInteractionAlreadyInWindow_SkipsWithoutCallingAgent()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example"),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example",
                "2026-06-20T00:00:00Z"),
            CreateInteraction("interaction-1", InteractionType.LinkedInConversation, "LinkedIn chat", "2026-06-18T09:00:00Z"),
            CreateParticipation("participation-1", "identity-linkedin", "interaction-1"),
            CreateInteraction("event-1", InteractionType.CalendarEvent, "AI Meetup", "2026-06-19T18:00:00Z"));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactAttributionWorker(
            dbContext,
            new FakeContactAttributionProcessor(_ =>
            {
                agentCalled = true;
                return new ContactAttributionDecision("event-1", 0.8, "Should not run");
            }),
            NullLogger<ContactAttributionWorker>.Instance);

        var result = await worker.RunAsync("contact-1");

        Assert.False(agentCalled);
        Assert.Equal(ContactAttributionWorker.ContactAttributionWorkStatus.Skipped, result.Status);
        Assert.Single(await fixture.LoadParticipationsAsync());
    }

    [Fact]
    public async Task RunAsync_WithNoCandidateEvents_SkipsWithoutCallingAgent()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example"),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example",
                "2026-06-20T00:00:00Z"));
        await using var dbContext = fixture.CreateDbContext();
        bool agentCalled = false;
        var worker = new ContactAttributionWorker(
            dbContext,
            new FakeContactAttributionProcessor(_ =>
            {
                agentCalled = true;
                return new ContactAttributionDecision("event-1", 0.8, "Should not run");
            }),
            NullLogger<ContactAttributionWorker>.Instance);

        var result = await worker.RunAsync("contact-1");

        Assert.False(agentCalled);
        Assert.Equal(ContactAttributionWorker.ContactAttributionWorkStatus.Skipped, result.Status);
        Assert.Empty(await fixture.LoadParticipationsAsync());
    }

    [Fact]
    public async Task RunAsync_WithChosenCandidate_PersistsSingleInferredParticipation()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1", "Alice Example"),
            CreateIdentity("identity-linkedin", "contact-1", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example",
                "2026-06-20T00:00:00Z"),
            CreateInteraction("event-1", InteractionType.CalendarEvent, "AI Meetup", "2026-06-19T18:00:00Z"),
            CreateInteraction("event-2", InteractionType.CalendarEvent, "Coffee", "2026-06-25T09:00:00Z"),
            CreateParticipation("stale-1", "identity-linkedin", "event-2", DataSourceMethod.Llm, DataSourceKind.LinkedInConnection));
        await using var dbContext = fixture.CreateDbContext();
        ContactAttributionContext? capturedContext = null;
        var worker = new ContactAttributionWorker(
            dbContext,
            new FakeContactAttributionProcessor(context =>
            {
                capturedContext = context;
                return new ContactAttributionDecision("event-1", 0.82, "Large public meetup close to the LinkedIn connection date.");
            }),
            NullLogger<ContactAttributionWorker>.Instance);

        var result = await worker.RunAsync("contact-1");
        var participations = await fixture.LoadParticipationsAsync();

        Assert.Equal(ContactAttributionWorker.ContactAttributionWorkStatus.Attributed, result.Status);
        Assert.NotNull(capturedContext);
        Assert.Equal(["event-1"], capturedContext!.CandidateEvents.Select(interaction => interaction.Id).ToArray());

        var participation = Assert.Single(participations);
        Assert.Equal("identity-linkedin", participation.ContactIdentityId);
        Assert.Equal("event-1", participation.InteractionId);
        Assert.Equal(DataSourceMethod.Llm, participation.SourceMethod);
        Assert.Equal(DataSourceKind.LinkedInConnection, participation.SourceKind);
        Assert.Equal(0.82, participation.SourceConfidence);
        Assert.Contains("2026-06-20T00:00:00.0000000Z", participation.SourceEvidence);
        Assert.Contains("Large public meetup", participation.SourceEvidence);
    }

    private static ContactEntity CreateContact(string id, string displayName) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.OutlookContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactIdentityEntity CreateIdentity(string id, string contactId, ContactIdentityType type, string value, string? sourceCreatedUtc) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            DisplayName = "Alice Example",
            Type = type,
            Value = value,
            SourceCreatedUtc = sourceCreatedUtc is null ? null : DateTime.Parse(sourceCreatedUtc),
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = type == ContactIdentityType.LinkedInProfileUrl ? DataSourceKind.LinkedInConnection : DataSourceKind.OutlookContact,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static InteractionEntity CreateInteraction(string id, InteractionType type, string title, string startedAtUtc) =>
        new()
        {
            Id = id,
            Type = type,
            Title = title,
            StartedAtUtc = DateTime.Parse(startedAtUtc),
            EndedAtUtc = DateTime.Parse(startedAtUtc),
            NeedsEnrichment = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = type == InteractionType.CalendarEvent ? DataSourceKind.CalendarEvent : DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = $"seed:{id}",
        };

    private static ParticipationEntity CreateParticipation(string id, string contactIdentityId, string interactionId, DataSourceMethod sourceMethod = DataSourceMethod.Deterministic,
        DataSourceKind sourceKind = DataSourceKind.EmailConversation) =>
        new()
        {
            Id = id,
            ContactIdentityId = contactIdentityId,
            InteractionId = interactionId,
            SourceMethod = sourceMethod,
            SourceKind = sourceKind,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private sealed class FakeContactAttributionProcessor(Func<ContactAttributionContext, ContactAttributionDecision> handler) : IContactAttributionProcessor
    {
        public Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(handler(context));
    }

    private sealed class DerivedDatabaseFixture(string databasePath) : IAsyncDisposable
    {
        public EvelynDerivedDbContext CreateDbContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            return new EvelynDerivedDbContext(optionsBuilder.Options);
        }

        public async Task SeedAsync(params object[] entities)
        {
            await using var dbContext = CreateDbContext();
            dbContext.AddRange(entities);
            await dbContext.SaveChangesAsync();
        }

        public async Task<IReadOnlyList<ParticipationEntity>> LoadParticipationsAsync()
        {
            await using var dbContext = CreateDbContext();
            return await dbContext.Participations
                .OrderBy(participation => participation.InteractionId)
                .ToListAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }

            await ValueTask.CompletedTask;
        }

        public static async Task<DerivedDatabaseFixture> CreateAsync()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"evelyn-contact-attribution-tests-{Guid.NewGuid():N}.db");
            var optionsBuilder = new DbContextOptionsBuilder<EvelynDerivedDbContext>();
            optionsBuilder.UseSqlite($"Data Source={databasePath};Foreign Keys=True;Pooling=False;");
            await using var dbContext = new EvelynDerivedDbContext(optionsBuilder.Options);
            await dbContext.CreateAsync();
            return new DerivedDatabaseFixture(databasePath);
        }
    }
}
