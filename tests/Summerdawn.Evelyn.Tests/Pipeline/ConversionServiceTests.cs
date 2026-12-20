using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class ConversionServiceTests
{
    [Theory]
    [InlineData(MicrosoftImportResource.Contacts, "Microsoft contacts", "MicrosoftContact")]
    [InlineData(MicrosoftImportResource.Email, "Microsoft email", "MicrosoftEmail")]
    [InlineData(MicrosoftImportResource.Calendar, "Microsoft calendar", "MicrosoftEvent")]
    public async Task ConvertMicrosoftAsync_InvokesOnlySelectedResource(MicrosoftImportResource resource, string expectedResource, string expectedType)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        var result = await service.ConvertMicrosoftAsync(resource);

        Assert.Equal(new ConversionResult(0, 0, 0, 0), result);
        Assert.Equal(expectedResource, Assert.Single(repository.LoadedResources));
        AssertCompletedRun(Assert.Single(await fixture.LoadPipelineRunsAsync()), expectedType, result);
    }

    [Theory]
    [InlineData(LinkedInImportResource.Connections, "LinkedIn connections", "LinkedInConnection")]
    [InlineData(LinkedInImportResource.Inbox, "LinkedIn inbox", "LinkedInMessage")]
    public async Task ConvertLinkedInAsync_InvokesOnlySelectedResource(LinkedInImportResource resource, string expectedResource, string expectedType)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        var result = await service.ConvertLinkedInAsync(resource);

        Assert.Equal(new ConversionResult(0, 0, 0, 0), result);
        Assert.Equal(expectedResource, Assert.Single(repository.LoadedResources));
        AssertCompletedRun(Assert.Single(await fixture.LoadPipelineRunsAsync()), expectedType, result);
    }

    [Fact]
    public async Task ConvertMicrosoftAsync_WithMultipleMessagesInOneConversation_CountsRawMessagesAndOneCreatedInteraction()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository
        {
            EmailMessages =
            [
                CreateEmail("message-1", "2025-01-01T10:00:00Z"),
                CreateEmail("message-2", "2025-01-01T11:00:00Z"),
            ],
        };
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        var before = DateTime.UtcNow;
        var result = await service.ConvertMicrosoftAsync(MicrosoftImportResource.Email);

        Assert.Equal(new ConversionResult(2, 1, 0, 0), result);
        Assert.Equal("Microsoft email", Assert.Single(repository.LoadedResources));
        var run = Assert.Single(await fixture.LoadPipelineRunsAsync());
        AssertCompletedRun(run, "MicrosoftEmail", result);
        var interaction = await dbContext.Interactions.SingleAsync();
        Assert.InRange(DateTime.ParseAsUtc(run.CreatedAtUtc), before, interaction.CreatedUtc);
        Assert.InRange(DateTime.ParseAsUtc(run.UpdatedAtUtc), interaction.CreatedUtc, DateTime.UtcNow);
    }

    [Theory]
    [InlineData(false, "Faulted")]
    [InlineData(true, "Canceled")]
    public async Task ConvertMicrosoftAsync_WhenFinalSaveIsInterrupted_RecordsFailureWithoutRetryingChanges(bool cancel, string expectedState)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository { EmailMessages = [CreateEmail("message-1", "2025-01-01T10:00:00Z")] };
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);
        using var cancellation = new CancellationTokenSource();
        int attempts = 0;
        dbContext.SavingChanges += (_, _) =>
        {
            // Ignore earlier saves of participant identities; interrupt the final graph commit only.
            if (dbContext.ChangeTracker.Entries<InteractionEntity>().Any() && ++attempts == 1)
            {
                if (cancel)
                {
                    cancellation.Cancel();
                    cancellation.Token.ThrowIfCancellationRequested();
                }

                throw new InvalidOperationException("alice@example.com");
            }
        };

        var error = await Record.ExceptionAsync(() => service.ConvertMicrosoftAsync(MicrosoftImportResource.Email, cancellation.Token));

        Assert.IsType(cancel ? typeof(OperationCanceledException) : typeof(InvalidOperationException), error);
        Assert.Equal(1, attempts);
        Assert.False(dbContext.ChangeTracker.HasChanges());
        Assert.Empty(await dbContext.Interactions.AsNoTracking().ToListAsync());
        var run = Assert.Single(await fixture.LoadPipelineRunsAsync());
        Assert.Equal("MicrosoftEmail", run.Type);
        Assert.Equal(expectedState, run.State);
        Assert.DoesNotContain("alice@example.com", run.DetailsJson + run.LastErrorResponseJson);
    }

    [Fact]
    public async Task ConvertMicrosoftAsync_WithUnsupportedResource_ThrowsWithoutRunningAWorker()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ConvertMicrosoftAsync((MicrosoftImportResource)int.MaxValue));

        Assert.Empty(repository.LoadedResources);
    }

    [Fact]
    public async Task ConvertLinkedInAsync_WithUnsupportedResource_ThrowsWithoutRunningAWorker()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ConvertLinkedInAsync((LinkedInImportResource)int.MaxValue));

        Assert.Empty(repository.LoadedResources);
    }

    private static void AssertCompletedRun(DerivedDatabaseFixture.PipelineRunRow run, string type, ConversionResult result)
    {
        Assert.Equal("Convert", run.Operation);
        Assert.Equal(type, run.Type);
        Assert.Equal("Completed", run.State);
        Assert.Null(run.LastErrorResponseJson);
        var details = JsonSerializer.Deserialize<Dictionary<string, int>>(run.DetailsJson)!;
        Assert.Equal(result.SourceCount, details["source"]);
        Assert.Equal(result.CreatedCount, details["created"]);
        Assert.Equal(result.UpdatedCount, details["updated"]);
        Assert.Equal(result.SkippedCount, details["skipped"]);
    }

    private static ContactManager CreateContactManager(EvelynDerivedDbContext dbContext) =>
        new(dbContext, new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions())));

    private static ConversionService CreateService(ConversionWorkerTestSupport.FakeRawRepository repository,
        EvelynDerivedDbContext dbContext, ContactManager contactManager)
    {
        var filter = new InteractionFilter(new UserIdentityHelper(Options.Create(new UserIdentityHelperOptions())));
        return new ConversionService(
            new MicrosoftContactConversionWorker(repository, dbContext, new MicrosoftContactConversionProcessor(),
                NullLogger<MicrosoftContactConversionWorker>.Instance),
            new LinkedInConnectionConversionWorker(repository, dbContext, new LinkedInConnectionConversionProcessor(),
                NullLogger<LinkedInConnectionConversionWorker>.Instance),
            new MicrosoftEmailConversionWorker(repository, dbContext, new MicrosoftEmailConversationSplitter(),
                new MicrosoftEmailConversionProcessor(contactManager, filter), NullLogger<MicrosoftEmailConversionWorker>.Instance),
            new LinkedInConversationConversionWorker(repository, dbContext, new LinkedInConversationSplitter(),
                new LinkedInConversationConversionProcessor(contactManager, filter), NullLogger<LinkedInConversationConversionWorker>.Instance),
            new MicrosoftEventConversionWorker(repository, dbContext, new MicrosoftEventConversionProcessor(contactManager, filter),
                NullLogger<MicrosoftEventConversionWorker>.Instance),
            dbContext, NullLogger<ConversionService>.Instance);
    }

    private static MicrosoftEmailRecord CreateEmail(string id, string sentAtUtc) =>
        new(id, "conversation-1", "Project update", null, "Alice Example", "alice@example.com", "Alice Example", "alice@example.com",
            DateTime.ParseAsUtc(sentAtUtc), null, null, DateTime.ParseAsUtc(sentAtUtc),
            [new MicrosoftEmailRecord.Participant("To", "Bob Example", "bob@example.com", 0)]);
}
