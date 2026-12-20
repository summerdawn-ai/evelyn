using System.Reflection;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Conversion;
using Summerdawn.Evelyn.Pipeline.Refinement;
using Summerdawn.Evelyn.Tests.Agents;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class InteractionEnrichmentWorkerTests
{
    [Fact]
    public async Task BuildSuggestedParticipationsAsync_SkipsConfiguredUserNames()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        await using var contactManager = new ContactManager(dbContext, CreateIdentityHelper());
        var worker = new InteractionEnrichmentWorker(
            dbContext,
            null!,
            null!,
            null!,
            contactManager,
            new UserIdentityHelper(
                Options.Create(
                    new UserIdentityHelperOptions
                    {
                        User = new UserIdentityDefinition
                        {
                            Names = ["Alice Example"],
                        },
                    })),
            NullLogger<InteractionEnrichmentWorker>.Instance);

        var method = typeof(InteractionEnrichmentWorker).GetMethod("BuildSuggestedParticipationsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var participationsTask = (Task<List<ParticipationEntity>>)method.Invoke(
            worker,
            [
                "interaction-1",
                new List<SuggestedInteractionMention>
                {
                    new("Alice Example", "from agent"),
                    new("Bob Example", "from agent"),
                },
                DataSourceKind.CalendarEvent,
                Array.Empty<string>(),
                new HashSet<string>(StringComparer.Ordinal),
                contactManager,
                CancellationToken.None,
            ])!;

        var participations = await participationsTask;
        var identities = await dbContext.ContactIdentities
            .Where(identity => identity.Type == ContactIdentityType.InteractionMention)
            .ToListAsync();

        Assert.Single(participations);
        Assert.Single(identities);
        Assert.Equal("Bob Example", identities[0].DisplayName);
        Assert.Equal(identities[0].Id, participations[0].ContactIdentityId);
    }

    [Theory]
    [InlineData(InteractionType.EmailConversation)]
    [InlineData(InteractionType.LinkedInConversation)]
    public async Task RunAsync_ConversationExtendedAfterRawRemoval_ReusesSavedEnrichment(InteractionType type)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var db = fixture.CreateDbContext();
        var user = CreateIdentityHelper();
        await using var contacts = new ContactManager(db, user);
        var filter = new InteractionFilter(user);
        var emails = new List<MicrosoftEmailRecord>();
        var linkedIn = new List<LinkedInMessageRecord>();
        var raw = new ConversionWorkerTestSupport.FakeRawRepository { EmailMessages = emails, LinkedInMessages = linkedIn };
        var factory = new StubAgentFactory(null);
        var prompts = new InteractionPromptBuilder(new(), new(), new());
        using var filtering = new InteractionFilteringProcessor(factory, null!, prompts, NullLogger<InteractionFilteringProcessor>.Instance);
        using var enrichment = new InteractionEnrichmentProcessor(factory, null!, prompts, NullLogger<InteractionEnrichmentProcessor>.Instance);
        var worker = new InteractionEnrichmentWorker(db, new InteractionRawContentLoader(raw, user), filtering, enrichment, contacts, user,
            NullLogger<InteractionEnrichmentWorker>.Instance);
        using var gate = new SemaphoreSlim(1, 1);
        var start = DateTime.ParseAsUtc("2025-01-01T10:00:00Z");

        var initial = await ConvertAsync(start, "Can we run a workshop?");
        string first = await EnrichAsync(initial);
        Assert.DoesNotContain("Previous Enrichment", first);
        Assert.Contains("2025-01-01 10:00:00 UTC", first);
        Assert.Contains("Can we run a workshop?", first);

        var overlap = await ConvertAsync(start.AddDays(1), "Sounds good.");
        Assert.Equal(initial.Id, overlap.Id);
        string repeated = await EnrichAsync(overlap);
        AssertPreviousEnrichment(repeated);
        Assert.Contains("Can we run a workshop?", repeated);
        Assert.Contains("Sounds good.", repeated);

        // Only the delayed import remains, sent exactly seven days after the previous window ended.
        emails.Clear();
        linkedIn.Clear();
        var extended = await ConvertAsync(start.AddDays(8), "The venue is booked.");
        Assert.Equal(initial.Id, extended.Id);
        Assert.Equal(start, extended.StartedAtUtc);
        Assert.Equal(start.AddDays(8), extended.EndedAtUtc);
        string latest = await EnrichAsync(extended);
        Assert.Contains($"Conversion description: {extended.Description}", latest);
        AssertPreviousEnrichment(latest);
        Assert.Contains("Available messages: 1", latest);
        Assert.Contains("Messages shown: 1", latest);
        Assert.Contains("The venue is booked.", latest);
        Assert.DoesNotContain("Can we run a workshop?", latest);
        Assert.DoesNotContain("Sounds good.", latest);

        static void AssertPreviousEnrichment(string prompt)
        {
            var previous = InteractionResponseParser.TryParseEnrichmentResponse(prompt.Split("## Previous Enrichment")[1]);
            Assert.NotNull(previous);
            Assert.Equal("Bob proposed a workshop.", previous.Summary);
            Assert.Equal("event planning", Assert.Single(previous.Topics));
        }

        async Task<InteractionEntity> ConvertAsync(DateTime sent, string text)
        {
            if (type == InteractionType.EmailConversation)
            {
                emails.Add(new MicrosoftEmailRecord($"message-{sent.Day}", "thread", "Workshop", text, "Bob Example", "bob@example.com",
                    null, null, sent, null, null, sent, []));
                await new MicrosoftEmailConversionWorker(raw, db, new(), new(contacts, filter), NullLogger<MicrosoftEmailConversionWorker>.Instance).RunAsync();
            }
            else
            {
                linkedIn.Add(new LinkedInMessageRecord(sent.Day, "thread", sent, "Workshop", null, null, "Bob Example", "Alice Example", null, null, text));
                await new LinkedInConversationConversionWorker(raw, db, new(), new(contacts, filter), NullLogger<LinkedInConversationConversionWorker>.Instance)
                    .RunAsync();
            }

            return await db.Interactions.AsNoTracking().SingleAsync();
        }

        async Task<string> EnrichAsync(InteractionEntity interaction)
        {
            Assert.True(interaction.NeedsEnrichment);
            var result = await worker.RunAsync(interaction.Id, gate);
            Assert.Equal(InteractionEnrichmentWorker.InteractionWorkStatus.Enriched, result.Status);
            Assert.False(await db.Interactions.AnyAsync(item => item.NeedsEnrichment));
            return Assert.Single(factory.Conversation.InputMessages).Text;
        }
    }

    [Theory]
    [InlineData(AgentKeys.PrivacyFilter)]
    [InlineData(AgentKeys.ConversationImportanceFilter)]
    [InlineData(AgentKeys.ConversationEnrichment)]
    public async Task RunAsync_WhenProcessorCannotParseResponse_ReturnsErrorAndPreservesState(string failingAgentKey)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        var timestamp = DateTime.ParseAsUtc("2025-01-01T10:00:00Z");
        await fixture.SeedAsync(new InteractionEntity
        {
            Id = "interaction-1",
            Type = InteractionType.LinkedInConversation,
            Summary = "Existing summary",
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            SourceReference = SourceReferenceCodec.LinkedInConversation("conversation-1", timestamp, timestamp),
        });
        await using var dbContext = fixture.CreateDbContext();
        var factory = new StubAgentFactory(failingAgentKey);
        var promptBuilder = new InteractionPromptBuilder(new(), new(), new());
        using var filteringProcessor = new InteractionFilteringProcessor(factory, null!, promptBuilder, NullLogger<InteractionFilteringProcessor>.Instance);
        using var enrichmentProcessor = new InteractionEnrichmentProcessor(factory, null!, promptBuilder, NullLogger<InteractionEnrichmentProcessor>.Instance);
        var worker = new InteractionEnrichmentWorker(dbContext, new EmptyRawContentLoader(), filteringProcessor, enrichmentProcessor,
            null!, null!, NullLogger<InteractionEnrichmentWorker>.Instance);
        using var mutationGate = new SemaphoreSlim(1, 1);

        var result = await worker.RunAsync("interaction-1", mutationGate);
        dbContext.ChangeTracker.Clear();
        var interaction = await dbContext.Interactions.SingleAsync();

        Assert.Equal(InteractionEnrichmentWorker.InteractionWorkStatus.Error, result.Status);
        Assert.True(interaction.NeedsEnrichment);
        Assert.Equal("Existing summary", interaction.Summary);
        Assert.Equal("seed", interaction.SourceEvidence);
        Assert.False(interaction.IsConfidential);
        Assert.False(interaction.IsIrrelevant);
        Assert.Empty(await dbContext.Participations.ToListAsync());
    }

    [Fact]
    public async Task RunAsync_WhenCancellationOccursDuringRawContentLoad_PropagatesCancellation()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            new InteractionEntity
            {
                Id = "interaction-1",
                Type = InteractionType.LinkedInConversation,
                StartedAtUtc = DateTime.ParseAsUtc("2025-01-01T10:00:00Z"),
                EndedAtUtc = DateTime.ParseAsUtc("2025-01-01T10:00:00Z"),
                NeedsEnrichment = true,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConversation,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                SourceReference = SourceReferenceCodec.LinkedInConversation(
                    "conversation-1",
                    DateTime.ParseAsUtc("2025-01-01T10:00:00Z"),
                    DateTime.ParseAsUtc("2025-01-01T10:00:00Z")),
            });

        await using var dbContext = fixture.CreateDbContext();
        using var cancellation = new CancellationTokenSource();
        using var mutationGate = new SemaphoreSlim(1, 1);
        var worker = new InteractionEnrichmentWorker(
            dbContext,
            new CancellingRawContentLoader(cancellation),
            null!,
            null!,
            null!,
            null!,
            NullLogger<InteractionEnrichmentWorker>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => worker.RunAsync("interaction-1", mutationGate, cancellation.Token));
    }

    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(
        Options.Create(
            new UserIdentityHelperOptions
            {
                User = new UserIdentityDefinition
                {
                    Names = ["Alice Example"],
                },
            }));

    private sealed class CancellingRawContentLoader(CancellationTokenSource cancellation) : IInteractionRawContentLoader
    {
        public Task<InteractionRawContent> LoadAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken = default)
        {
            cancellation.Cancel();
            return Task.FromCanceled<InteractionRawContent>(cancellationToken);
        }
    }

    private sealed class EmptyRawContentLoader : IInteractionRawContentLoader
    {
        public Task<InteractionRawContent> LoadAsync(ParsedSourceReference sourceReference, CancellationToken cancellationToken = default) =>
            Task.FromResult<InteractionRawContent>(new LinkedInInteractionRawContent([], null!));
    }

    private sealed class StubAgentFactory(string? failingAgentKey) : IAIAgentFactory
    {
        public MiddlewareRecordingAgent Conversation { get; } = new()
        {
            Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, """{"summary":"Bob proposed a workshop.","topics":["event planning"]}""")),
        };

        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
        {
            if (key == AgentKeys.ConversationEnrichment && key != failingAgentKey)
            {
                return Task.FromResult<AIAgent>(Conversation);
            }

            string response = key == failingAgentKey ? "not json" : key == AgentKeys.PrivacyFilter ? "{\"is_private\":false}" : "{\"is_important\":true}";
            return Task.FromResult<AIAgent>(new MiddlewareRecordingAgent { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) });
        }
    }
}
