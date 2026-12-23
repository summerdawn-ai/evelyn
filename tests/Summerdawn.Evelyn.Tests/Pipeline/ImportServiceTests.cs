using System.Data;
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

        var runId = await service.ImportMicrosoftAsync(MicrosoftResource.Contacts);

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

        var runId = await service.ImportMicrosoftFullAsync(MicrosoftResource.Contacts);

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

        var runId = await service.ImportLinkedInAsync(LinkedInResource.Connections);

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

        var runId = await service.ImportLinkedInFullAsync(LinkedInResource.Connections);

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInConnection"));
        Assert.Equal("Completed", (await fixture.LoadRunAsync(runId)).State);
    }

    [Theory]
    [InlineData("MicrosoftContact", false)]
    [InlineData("MicrosoftContact", true)]
    [InlineData("LinkedInConnection", false)]
    [InlineData("LinkedInConnection", true)]
    public async Task ImportFullAsync_ReplacedDuringDownload_RejectsStalePageAndRollsBackWrites(string resource, bool empty)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        await using var other = new SqliteEvelynRawRepositoryForImport(Path.Combine(fixture.DirectoryPath, "raw.db"));
        var handler = new ReplacingHandler(other, resource, empty);
        var service = CreateService(() => CreateMicrosoftWorker(fixture.ImportRepository, handler, out _),
            () => CreateLinkedInWorker(fixture.ImportRepository, handler));

        var conflict = await Assert.ThrowsAsync<DBConcurrencyException>(() => resource == "MicrosoftContact"
            ? service.ImportMicrosoftFullAsync(MicrosoftResource.Contacts)
            : service.ImportLinkedInFullAsync(LinkedInResource.Connections));

        var interrupted = await other.LoadLatestRunAsync(resource, ["Interrupted"]);
        Assert.NotNull(interrupted);
        Assert.Contains(interrupted.Id.ToString(), conflict.Message);
        Assert.Null(interrupted.LastErrorResponseJson);
        Assert.Equal(0, await fixture.Repository.CountAsync(resource));
    }

    private sealed class ReplacingHandler(SqliteEvelynRawRepositoryForImport repository, string resource, bool empty) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await repository.CreateRunAsync(resource, detailsJson: "{}", cancellationToken);
            string page = resource == "MicrosoftContact"
                ? empty ? """{"value":[]}""" : ImportWorkerFixture.CreateMicrosoftContactsPage("stale")
                : empty ? """{"elements":[]}""" : ImportWorkerFixture.CreateLinkedInConnectionsPage("https://www.linkedin.com/in/stale");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page) };
        }
    }

    private static ImportService CreateService(Func<MicrosoftImportWorker> microsoftWorkerFactory, Func<LinkedInImportWorker> linkedInWorkerFactory) =>
        new(microsoftWorkerFactory, linkedInWorkerFactory, NullLogger<ImportService>.Instance);

    private static MicrosoftImportWorker CreateMicrosoftWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler, out ImportWorkerFixture.RequestRecorder recorder) =>
        ImportWorkerFixture.CreateMicrosoftWorker(repository, handler, out recorder);

    private static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler) =>
        ImportWorkerFixture.CreateLinkedInWorker(repository, handler);
}
