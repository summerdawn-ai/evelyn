using System.Reflection;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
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
                        User = new UserOptions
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
                User = new UserOptions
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

    private sealed class StubAgentFactory(string failingAgentKey) : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
        {
            string response = key == failingAgentKey ? "not json" : key == AgentKeys.PrivacyFilter ? "{\"is_private\":false}" : "{\"is_important\":true}";
            return Task.FromResult<AIAgent>(new MiddlewareRecordingAgent { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) });
        }
    }
}
