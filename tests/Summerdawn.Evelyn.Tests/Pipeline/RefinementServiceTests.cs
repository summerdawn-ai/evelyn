using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class RefinementServiceTests
{
    [Fact]
    public async Task DeduplicateContactsAsync_WithNoUnresolvedIdentities_RecordsCompletedPass()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var attributionProcessor = new FakeContactAttributionProcessor(_ => throw new InvalidOperationException());
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        await service.DeduplicateContactsAsync();

        var run = Assert.Single(await fixture.LoadRunsAsync());
        Assert.Equal("Refine", run.Operation);
        Assert.Equal("ContactDeduplication", run.Type);
        Assert.Equal("Completed", run.State);
        var details = JsonSerializer.Deserialize<Dictionary<string, int>>(run.DetailsJson)!;
        Assert.Equal(0, details["processed"]);
        Assert.Equal(0, details["errors"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public async Task RollupContactsAsync_WithNoCandidateEvents_DoesNotProcessContactUntilCandidateIsImported(int? maxConcurrentWorkers)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"));
        var attributionProcessor = new FakeContactAttributionProcessor(_ => new ContactAttributionDecision(null, null, null));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor(), maxConcurrentWorkers);
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        var firstResult = await service.RollupContactsAsync();
        Assert.Equal(0, attributionProcessor.Calls);
        Assert.Equal(0, firstResult.ContactsProcessed);
        Assert.Equal(0, firstResult.ContactsSkipped);
        Assert.Null((await fixture.LoadContactAsync("contact-1"))!.LastRollupUtc);

        await fixture.SeedAsync(CreateInteraction("event-1", "AI Meetup", "2026-06-19T18:00:00Z"));
        var secondResult = await service.RollupContactsAsync();
        var contactAfterSecondRun = await fixture.LoadContactAsync("contact-1");
        var thirdResult = await service.RollupContactsAsync();

        Assert.Equal(1, attributionProcessor.Calls);
        Assert.Equal(1, secondResult.ContactsProcessed);
        Assert.Equal(1, secondResult.ContactsSkipped);
        Assert.NotNull(contactAfterSecondRun);
        Assert.NotNull(contactAfterSecondRun.LastRollupUtc);
        Assert.Equal(0, thirdResult.ContactsProcessed);
        Assert.Equal(0, thirdResult.ContactsSkipped);
        Assert.Equal(0, thirdResult.Errors);
    }

    [Fact]
    public async Task RollupContactsAsync_WithCandidateEventsImportedBeforeContact_AttributesTheContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateInteraction("event-1", "AI Meetup", "2026-06-19T18:00:00Z"));
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"));
        var attributionProcessor = new FakeContactAttributionProcessor(_ => new ContactAttributionDecision(null, null, null));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        var result = await service.RollupContactsAsync();

        Assert.Equal(1, attributionProcessor.Calls);
        Assert.Equal(1, result.ContactsProcessed);
        Assert.Equal(1, result.ContactsSkipped);
        Assert.NotNull((await fixture.LoadContactAsync("contact-1"))!.LastRollupUtc);
    }

    [Fact]
    public async Task RollupContactsAsync_WhenOneAttributionFails_RecordsPartialPrepassAndIndependentRollupCounts()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var secondIdentity = CreateLinkedInIdentity("identity-2", "contact-2", "2026-06-20T00:00:00Z");
        secondIdentity.Value = "https://www.linkedin.com/in/bob-example";
        await fixture.SeedAsync(CreateContact("contact-1"), CreateLinkedInIdentity("identity-1", "contact-1", "2026-06-20T00:00:00Z"),
            CreateContact("contact-2"), secondIdentity, CreateInteraction("event-1", "AI Meetup", "2026-06-19T18:00:00Z"));
        var attributionProcessor = new FakeContactAttributionProcessor(context => context.Contact.Id == "contact-1"
            ? new ContactAttributionDecision("event-1", 0.9, "seed")
            : throw new InvalidOperationException("Private contact details"));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        var result = await service.RollupContactsAsync();

        Assert.Equal(2, result.ContactsProcessed);
        Assert.Equal(1, result.Errors);
        var runs = await fixture.LoadRunsAsync();
        Assert.Equal(["ContactAttribution", "ContactRollup"], runs.Select(run => run.Type).ToArray());
        Assert.Equal("Partial", runs[0].State);
        var attribution = JsonSerializer.Deserialize<Dictionary<string, int>>(runs[0].DetailsJson)!;
        Assert.Equal(1, attribution["processed"]);
        Assert.Equal(1, attribution["errors"]);
        Assert.Equal("Completed", runs[1].State);
        var rollup = JsonSerializer.Deserialize<Dictionary<string, int>>(runs[1].DetailsJson)!;
        Assert.Equal(1, rollup["processed"]);
        Assert.Equal(0, rollup["errors"]);
    }

    [Fact]
    public async Task RollupContactsAsync_WithNewCandidateEvent_ReattributesUsingAllCandidatesAndReplacesInference()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"),
            CreateInteraction("event-1", "Daily standup", "2026-06-18T09:00:00Z"));
        var attributionProcessor = new FakeContactAttributionProcessor(context =>
            new ContactAttributionDecision(context.CandidateEvents.Count == 1 ? "event-1" : "event-2", 0.9, "seed"));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        await service.RollupContactsAsync();
        Assert.Equal(["event-1"], (await fixture.LoadParticipationsAsync()).Select(participation => participation.InteractionId).ToArray());

        // Ensure the imported candidate's update timestamp is newer than the first rollup watermark.
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        await fixture.SeedAsync(CreateInteraction("event-2", "AI conference", "2026-06-19T12:00:00Z"));
        await service.RollupContactsAsync();
        var thirdResult = await service.RollupContactsAsync();

        Assert.Equal(2, attributionProcessor.Calls);
        Assert.Equal(["event-1", "event-2"], attributionProcessor.CandidateEventIdsByCall[1]);
        Assert.Equal(["event-2"], (await fixture.LoadParticipationsAsync()).Select(participation => participation.InteractionId).ToArray());
        Assert.Equal(0, thirdResult.ContactsProcessed);
        Assert.Equal(0, thirdResult.ContactsSkipped);
        Assert.Equal(0, thirdResult.Errors);
    }

    [Fact]
    public async Task RollupContactsAsync_WithCandidateImportedDuringAttribution_RetriesWithoutAdvancingRollupWatermark()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"),
            CreateInteraction("event-1", "Daily standup", "2026-06-18T09:00:00Z"));
        var attributionProcessor = new BlockingContactAttributionProcessor("event-1");
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        // Hold the agent response open so this seed simulates a candidate imported during review.
        var firstBatch = service.RollupContactsAsync();
        await attributionProcessor.WaitUntilStartedAsync();
        await fixture.SeedAsync(CreateInteraction("event-2", "AI conference", "2026-06-19T12:00:00Z"));
        attributionProcessor.Release();
        await firstBatch;

        Assert.Null((await fixture.LoadContactAsync("contact-1"))!.LastRollupUtc);

        await service.RollupContactsAsync();

        Assert.Equal(2, attributionProcessor.Calls);
        Assert.Equal(["event-1", "event-2"], attributionProcessor.CandidateEventIdsByCall[1]);
    }

    [Fact]
    public async Task RollupContactsAsync_WithGenuineInteractionBeforeConnection_DoesNotSelectContactForAttribution()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"),
            CreateInteraction("event-1", "AI Meetup", "2026-06-19T18:00:00Z"),
            CreateInteraction("interaction-1", "Intro email", "2026-06-10T09:00:00Z", InteractionType.EmailConversation),
            CreateParticipation("participation-1", "identity-linkedin", "interaction-1"));
        var attributionProcessor = new FakeContactAttributionProcessor(_ => new ContactAttributionDecision("event-1", 0.9, "Should not run"));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        var result = await service.RollupContactsAsync();

        Assert.Equal(0, attributionProcessor.Calls);
        Assert.Equal(1, result.ContactsProcessed);
        Assert.Equal(0, result.ContactsSkipped);
        Assert.Equal(0, result.Errors);
    }

    [Fact]
    public async Task RollupContactsAsync_WithNewGenuineInteractionBeforeConnection_RemovesPriorInferenceWithoutCallingAgent()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            CreateContact("contact-1"),
            CreateLinkedInIdentity("identity-linkedin", "contact-1", "2026-06-20T00:00:00Z"),
            CreateInteraction("event-1", "AI Meetup", "2026-06-19T18:00:00Z"));
        var attributionProcessor = new FakeContactAttributionProcessor(_ => new ContactAttributionDecision("event-1", 0.9, "seed"));
        await using var provider = CreateServiceProvider(fixture, attributionProcessor, new FakeContactRollupProcessor());
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<RefinementService>();

        await service.RollupContactsAsync();
        Assert.Equal(["event-1"], (await fixture.LoadParticipationsAsync()).Select(participation => participation.InteractionId).ToArray());

        // Ensure the newly linked evidence is newer than the watermark created by the first batch.
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        await fixture.SeedAsync(
            CreateInteraction("interaction-1", "Intro email", "2026-06-10T09:00:00Z", InteractionType.EmailConversation),
            CreateParticipation("participation-1", "identity-linkedin", "interaction-1"));
        await service.RollupContactsAsync();

        Assert.Equal(1, attributionProcessor.Calls);
        Assert.Equal(["interaction-1"], (await fixture.LoadParticipationsAsync()).Select(participation => participation.InteractionId).ToArray());
    }

    [Fact]
    public async Task RollupContactsAsync_CompleteResult_ReplacesOnlyRollupAttributesAndPreservesNotes()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var contact = CreateContact("contact-1");
        var maps = CreateAttribute("maps", DataSourceKind.ContactRollup);
        maps.SourceEvidence = "Tentative interest from workshop attendance.";
        maps.SourceConfidence = 0.5;
        var travel = CreateAttribute("travel", DataSourceKind.User);
        travel.SourceMethod = DataSourceMethod.Manual;
        contact.Attributes =
        [
            maps,
            CreateAttribute("obsolete", DataSourceKind.ContactRollup),
            CreateAttribute("art", DataSourceKind.ContactEnrichment),
            travel,
            CreateAttribute("wayfinding", DataSourceKind.ContactEnrichment),
        ];
        contact.Notes =
        [
            new ContactNoteEntity
            {
                Id = "memo",
                ContactId = contact.Id,
                Type = NoteType.MeetingMemo,
                Text = "Old memo",
                SourceKind = DataSourceKind.ContactRollup,
                SourceMethod = DataSourceMethod.Llm,
            },
        ];
        await fixture.SeedAsync(contact,
            CreateLinkedInIdentity("identity", contact.Id, "2026-06-20T00:00:00Z"),
            CreateInteraction("email", "Maps", "2026-06-10T09:00:00Z", InteractionType.EmailConversation),
            CreateParticipation("participation", "identity", "email"));
        var result = new ContactRollupResult("Collaborated on maps.", ContactRelationship.Professional, RelationshipStrength.Medium,
        [
            new(AttributeType.Topic, "maps", null, AttributeStability.Durable) { Evidence = "Explicit interest in June email." },
            new(AttributeType.Topic, "wayfinding", null, AttributeStability.Durable) { Evidence = "Discussed in June email.", Confidence = 0.65 },
        ]);
        await using var provider = CreateServiceProvider(fixture, new FakeContactAttributionProcessor(_ => throw new InvalidOperationException()),
            new FakeContactRollupProcessor(result));
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<RefinementService>().RollupContactsAsync();

        var saved = await fixture.LoadContactAsync(contact.Id);
        Assert.NotNull(saved);
        Assert.Equal(result.History, saved.History);
        Assert.Equal(result.Relationship, saved.Relationship);
        Assert.Equal(result.RelationshipStrength, saved.RelationshipStrength);
        Assert.Equal("Old memo", Assert.Single(saved.Notes).Text);
        Assert.Equal(5, saved.Attributes.Count);
        Assert.Contains(saved.Attributes, row => row.Id == "wayfinding" && row.SourceKind == DataSourceKind.ContactEnrichment);
        Assert.Contains(saved.Attributes, row => row.Id == "travel" && row.SourceMethod == DataSourceMethod.Manual);
        var updated = Assert.Single(saved.Attributes, row => row.Id == "maps");
        Assert.Equal(AttributeStability.Durable, updated.Stability);
        Assert.Equal("Explicit interest in June email.", updated.SourceEvidence);
        Assert.Null(updated.SourceConfidence);
        Assert.Contains(saved.Attributes, row => row.Id == "art" && row.SourceKind == DataSourceKind.ContactEnrichment);
        var added = Assert.Single(saved.Attributes, row => row.Value == "wayfinding" && row.SourceKind == DataSourceKind.ContactRollup);
        Assert.Equal("Discussed in June email.", added.SourceEvidence);
        Assert.Equal(0.65, added.SourceConfidence);

        static ContactAttributeEntity CreateAttribute(string value, DataSourceKind source) =>
            new()
            {
                Id = value,
                ContactId = "contact-1",
                Type = AttributeType.Topic,
                Value = value,
                Stability = AttributeStability.Transient,
                SourceKind = source,
                SourceMethod = DataSourceMethod.Llm,
            };
    }

    private static ServiceProvider CreateServiceProvider(DerivedDatabaseFixture fixture, IContactAttributionProcessor attributionProcessor,
        IContactRollupProcessor rollupProcessor, int? maxConcurrentWorkers = 1)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDbContextFactory<EvelynDerivedDbContext>>(fixture);
        services.AddScoped(_ => fixture.CreateDbContext());
        services.AddScoped<ContactAttributionWorker>();
        services.AddScoped<ContactRollupWorker>();
        services.AddScoped<RefinementService>();
        services.AddSingleton(attributionProcessor);
        services.AddSingleton(rollupProcessor);
        services.AddSingleton<IContactManager>(new FakeContactManager());
        services.AddSingleton<IOptions<RefinementServiceOptions>>(Options.Create(new RefinementServiceOptions { MaxConcurrentWorkers = maxConcurrentWorkers }));
        return services.BuildServiceProvider();
    }

    private static ContactEntity CreateContact(string id) =>
        new()
        {
            Id = id,
            DisplayName = "Alice Example",
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConnection,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static ContactIdentityEntity CreateLinkedInIdentity(string id, string contactId, string sourceCreatedUtc) =>
        new()
        {
            Id = id,
            ContactId = contactId,
            DisplayName = "Alice Example",
            Type = ContactIdentityType.LinkedInProfileUrl,
            Value = "https://www.linkedin.com/in/alice-example",
            SourceCreatedUtc = DateTime.ParseAsUtc(sourceCreatedUtc),
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConnection,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private static InteractionEntity CreateInteraction(string id, string title, string startedAtUtc, InteractionType type = InteractionType.CalendarEvent) =>
        new()
        {
            Id = id,
            Type = type,
            Title = title,
            StartedAtUtc = DateTime.ParseAsUtc(startedAtUtc),
            EndedAtUtc = DateTime.ParseAsUtc(startedAtUtc),
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = type == InteractionType.CalendarEvent ? DataSourceKind.CalendarEvent : DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = $"seed:{id}",
        };

    private static ParticipationEntity CreateParticipation(string id, string contactIdentityId, string interactionId) =>
        new()
        {
            Id = id,
            ContactIdentityId = contactIdentityId,
            InteractionId = interactionId,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
        };

    private sealed class FakeContactAttributionProcessor(Func<ContactAttributionContext, ContactAttributionDecision> handler) : IContactAttributionProcessor
    {
        public int Calls { get; private set; }
        public List<string[]> CandidateEventIdsByCall { get; } = [];

        public Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(Invoke(context));

        private ContactAttributionDecision Invoke(ContactAttributionContext context)
        {
            Calls++;
            CandidateEventIdsByCall.Add(context.CandidateEvents.Select(candidate => candidate.Id).ToArray());
            return handler(context);
        }
    }

    private sealed class BlockingContactAttributionProcessor(string interactionId) : IContactAttributionProcessor
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls { get; private set; }
        public List<string[]> CandidateEventIdsByCall { get; } = [];

        public async Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            CandidateEventIdsByCall.Add(context.CandidateEvents.Select(candidate => candidate.Id).ToArray());
            started.TrySetResult();
            await released.Task.WaitAsync(cancellationToken);
            return new ContactAttributionDecision(interactionId, 0.9, "seed");
        }

        public async Task WaitUntilStartedAsync() => await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        public void Release() => released.TrySetResult();
    }

    private sealed class FakeContactRollupProcessor(ContactRollupResult? result = null) : IContactRollupProcessor
    {
        public Task<ContactRollupResult> RollupAsync(ContactRollupContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(result ?? new ContactRollupResult("Reviewed the interaction.", ContactRelationship.Unknown, RelationshipStrength.Weak, []));
    }

    private sealed class FakeContactManager : IContactManager
    {
        public Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind,
            DataSourceMethod sourceMethod, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Contact management is not used by contact attribution or rollup.");

        public Task<ContactIdentityEntity?> GetOrCreateInteractionMentionIdentityAsync(string interactionId, string? displayName, string? evidence, DataSourceKind sourceKind,
            DataSourceMethod sourceMethod, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Contact management is not used by contact attribution or rollup.");
    }
}
