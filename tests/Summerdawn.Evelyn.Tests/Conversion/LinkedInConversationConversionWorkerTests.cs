using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class LinkedInConversationConversionWorkerTests
{
    [Fact]
    public async Task RunAsync_WithExactExistingWindow_SkipsDuplicateRerun()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var seedContext = fixture.CreateDbContext();
        await seedContext.Interactions.AddAsync(
            new InteractionEntity
            {
                Id = "interaction-1",
                Type = InteractionType.LinkedInConversation,
                Title = "Existing LinkedIn thread",
                Description = "seed",
                    StartedAtUtc = DateTime.ParseAsUtc("2025-01-01T10:00:00Z"),
                    EndedAtUtc = DateTime.ParseAsUtc("2025-01-01T10:00:00Z"),
                NeedsEnrichment = false,
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.LinkedInConversation,
                SourceConfidence = 1.0,
                SourceEvidence = "seed",
                    SourceReference = SourceReferenceCodec.LinkedInConversation("conversation-1", DateTime.ParseAsUtc("2025-01-01T10:00:00Z"), DateTime.ParseAsUtc("2025-01-01T10:00:00Z")),
            });
        await seedContext.SaveChangesAsync();

        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new LinkedInConversationConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                LinkedInMessages =
                [
                    new LinkedInMessageRecord(1, "conversation-1", DateTime.ParseAsUtc("2025-01-01T10:00:00Z"), "Hello", "Hello", null, "Alice Example", "Bob Example", null, null, "Hi"),
                ],
            },
            workerContext,
            new LinkedInConversationSplitter(),
            new LinkedInConversationConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<LinkedInConversationConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        Assert.Equal(1, await verifyContext.Interactions.CountAsync());
    }

    [Fact]
    public async Task RunAsync_WithFilteredConversation_SkipsPersistingInteraction()
    {
        await using var fixture = await ConversionWorkerTestSupport.DerivedDatabaseFixture.CreateAsync();
        await using var workerContext = fixture.CreateDbContext();
        await using var workerContactManager = new ContactManager(workerContext, CreateIdentityHelper());
        var worker = new LinkedInConversationConversionWorker(
            new ConversionWorkerTestSupport.FakeRawRepository
            {
                LinkedInMessages =
                [
                    new LinkedInMessageRecord(1, "conversation-1", DateTime.ParseAsUtc("2025-01-01T10:00:00Z"), "Hello", "Hello", null, "Björn Jarisch", "LinkedIn Member", null, null, "Hi"),
                ],
            },
            workerContext,
            new LinkedInConversationSplitter(),
            new LinkedInConversationConversionProcessor(workerContactManager, CreateFilter()),
            NullLogger<LinkedInConversationConversionWorker>.Instance);

        var result = await worker.RunAsync();

        Assert.Equal((1, 1, 0, 0, 1), result);

        await using var verifyContext = fixture.CreateDbContext();
        Assert.Empty(await verifyContext.Interactions.ToListAsync());
    }

    private static IInteractionFilter CreateFilter() => new InteractionFilter(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        Names = ["Björn%"],
                    },
                })));

    private static IUserIdentityHelper CreateIdentityHelper() => new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions()));
}
