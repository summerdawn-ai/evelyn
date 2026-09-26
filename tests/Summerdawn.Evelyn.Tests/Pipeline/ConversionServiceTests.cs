using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Conversion;
using Summerdawn.Evelyn.Tests.Pipeline.Conversion;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class ConversionServiceTests
{
    [Theory]
    [InlineData(MicrosoftImportResource.Contacts, "Microsoft contacts")]
    [InlineData(MicrosoftImportResource.Email, "Microsoft email")]
    [InlineData(MicrosoftImportResource.Calendar, "Microsoft calendar")]
    public async Task ConvertMicrosoftAsync_InvokesOnlySelectedResource(MicrosoftImportResource resource, string expectedResource)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        var result = await service.ConvertMicrosoftAsync(resource);

        Assert.Equal(new ConversionResult(0, 0, 0, 0), result);
        Assert.Equal(expectedResource, Assert.Single(repository.LoadedResources));
    }

    [Theory]
    [InlineData(LinkedInImportResource.Connections, "LinkedIn connections")]
    [InlineData(LinkedInImportResource.Inbox, "LinkedIn inbox")]
    public async Task ConvertLinkedInAsync_InvokesOnlySelectedResource(LinkedInImportResource resource, string expectedResource)
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await using var dbContext = fixture.CreateDbContext();
        var repository = new ConversionWorkerTestSupport.FakeRawRepository();
        await using var contactManager = CreateContactManager(dbContext);
        var service = CreateService(repository, dbContext, contactManager);

        var result = await service.ConvertLinkedInAsync(resource);

        Assert.Equal(new ConversionResult(0, 0, 0, 0), result);
        Assert.Equal(expectedResource, Assert.Single(repository.LoadedResources));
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

        var result = await service.ConvertMicrosoftAsync(MicrosoftImportResource.Email);

        Assert.Equal(new ConversionResult(2, 1, 0, 0), result);
        Assert.Equal("Microsoft email", Assert.Single(repository.LoadedResources));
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
            NullLogger<ConversionService>.Instance);
    }

    private static MicrosoftEmailRecord CreateEmail(string id, string sentAtUtc) =>
        new(id, "conversation-1", "Project update", null, "Alice Example", "alice@example.com", "Alice Example", "alice@example.com",
            DateTime.ParseAsUtc(sentAtUtc), null, null, DateTime.ParseAsUtc(sentAtUtc),
            [new MicrosoftEmailRecord.Participant("To", "Bob Example", "bob@example.com", 0)]);
}
