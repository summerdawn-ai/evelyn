using System.Reflection;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Refinement;
using Summerdawn.Evelyn.Tests.Conversion;

namespace Summerdawn.Evelyn.Tests.Refinement;

public sealed class InteractionEnrichmentWorkerTests
{
    [Fact]
    public async Task BuildSuggestedParticipationsAsync_SkipsConfiguredUserNames()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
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

    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(
        Options.Create(
            new UserIdentityHelperOptions
            {
                User = new UserOptions
                {
                    Names = ["Alice Example"],
                },
            }));
}
