using System.Net;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Tests.Pipeline;

public sealed class ImportServiceTests
{
    [Fact]
    public async Task ImportMicrosoftAsync_UsesMicrosoftWorkerFactory()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var microsoftWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, ImportWorkerFixture.CreateMicrosoftContactsPage("contact-1"))), out _);
        var service = CreateService(() => microsoftWorker, () => throw new InvalidOperationException("LinkedIn worker factory should not be called."));

        var runId = await service.ImportMicrosoftAsync(MicrosoftImportResource.Contacts);

        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
        Assert.Equal("Completed", (await fixture.LoadRunAsync(runId)).State);
    }

    [Fact]
    public async Task ImportMicrosoftFullAsync_UsesMicrosoftWorkerFactory()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var microsoftWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, ImportWorkerFixture.CreateMicrosoftContactsPage("contact-1"))), out _);
        var service = CreateService(() => microsoftWorker, () => throw new InvalidOperationException("LinkedIn worker factory should not be called."));

        var runId = await service.ImportMicrosoftFullAsync(MicrosoftImportResource.Contacts);

        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
        Assert.Equal("Completed", (await fixture.LoadRunAsync(runId)).State);
    }

    [Fact]
    public async Task ImportLinkedInAsync_UsesLinkedInWorkerFactory()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var linkedInWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, ImportWorkerFixture.CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var service = CreateService(() => throw new InvalidOperationException("Microsoft worker factory should not be called."), () => linkedInWorker);

        var runId = await service.ImportLinkedInAsync(LinkedInImportResource.Connections);

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInConnection"));
        Assert.Equal("Completed", (await fixture.LoadRunAsync(runId)).State);
    }

    [Fact]
    public async Task ImportLinkedInFullAsync_UsesLinkedInWorkerFactory()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var linkedInWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, ImportWorkerFixture.CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var service = CreateService(() => throw new InvalidOperationException("Microsoft worker factory should not be called."), () => linkedInWorker);

        var runId = await service.ImportLinkedInFullAsync(LinkedInImportResource.Connections);

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInConnection"));
        Assert.Equal("Completed", (await fixture.LoadRunAsync(runId)).State);
    }

    private static ImportService CreateService(Func<MicrosoftImportWorker> microsoftWorkerFactory, Func<LinkedInImportWorker> linkedInWorkerFactory) =>
        new(microsoftWorkerFactory, linkedInWorkerFactory, NullLogger<ImportService>.Instance);

    private static MicrosoftImportWorker CreateMicrosoftWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler, out ImportWorkerFixture.RequestRecorder recorder) =>
        ImportWorkerFixture.CreateMicrosoftWorker(repository, handler, out recorder);

    private static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler) =>
        ImportWorkerFixture.CreateLinkedInWorker(repository, handler);
}
