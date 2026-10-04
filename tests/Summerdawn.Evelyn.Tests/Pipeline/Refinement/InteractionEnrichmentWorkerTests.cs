using System.Reflection;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Refinement;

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
}
