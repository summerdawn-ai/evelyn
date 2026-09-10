using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

public sealed class LinkedInImportWorkerTests
{
    [Fact]
    public async Task RunAsync_HappyPath_CompletesRunAndWritesData()
    {
        // Create an isolated raw database and a page sequence with one successful payload.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        var runId = await worker.RunAsync(LinkedInImportResource.Connections, ImportMode.Full);

        // The run should complete and produce one raw connection row.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInConnection"));
    }

    [Fact]
    public async Task RunAsync_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        // Arrange a successful first page followed by a fault so we can inspect the saved checkpoint.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice", "https://www.linkedin.com/in/alice?page=1")),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Connections, ImportMode.Full);

        // The checkpoint should still describe the last completed page when the run faults.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal(1, details.NextStart);
    }

    [Fact]
    public async Task RunAsync_ResumeMode_ContinuesStoredPayload()
    {
        // Seed a faulted run so resume has a stored cursor to continue from.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPage(0, "2026-06-01T09:00:00Z", nextStart: 1)),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await firstWorker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Full);
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);

        // Resume from the saved cursor and finish the remaining page.
        var resumeWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPage(1, "2026-06-02T09:00:00Z", nextStart: 2)),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var resumedRunId = await resumeWorker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Resume, resumeRunId: runId);

        // The same run should complete and contain both imported inbox rows.
        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(2, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task RunAsync_IncrementalMode_SkipsPagesOlderThanTheBaseline()
    {
        // Build an inbox stream where the first page is older than the requested cutoff.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = DateTime.ParseAsUtc("2026-06-01T00:00:00Z");
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPage(0, "2026-05-01T09:00:00Z", nextStart: 1)),
                (HttpStatusCode.OK, CreateLinkedInInboxPage(1, "2026-06-02T09:00:00Z", nextStart: 2)),
                (HttpStatusCode.OK, CreateLinkedInInboxPage(1, "2026-06-02T09:00:00Z", nextStart: 2)),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Incremental, fromTimestampUtc: fromTimestampUtc);

        // The older page should be skipped, leaving only the newer inbox row imported.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    private static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var pageClient = new LinkedInDmaPageClient(client);
        return new LinkedInImportWorker(repository, pageClient, Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }), NullLogger<LinkedInImportWorker>.Instance);
    }

    private static string CreateLinkedInConnectionsPage(string profileUrl, string? nextHref = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["elements"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["snapshotData"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["URL"] = profileUrl,
                            ["First Name"] = "Alice",
                            ["Last Name"] = "Example",
                            ["Connected On"] = "20 May 2026",
                        },
                    },
                },
            },
            ["paging"] = new Dictionary<string, object?>
            {
                ["links"] = nextHref is null
                    ? Array.Empty<object>()
                    : new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["rel"] = "next",
                            ["href"] = nextHref,
                        },
                    },
            },
        };

        return JsonSerializer.Serialize(payload);
    }

    private static string CreateLinkedInInboxPage(int start, string date, int? nextStart = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["elements"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["snapshotData"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["CONVERSATION ID"] = $"conversation-{start}",
                            ["DATE"] = date,
                            ["SUBJECT"] = $"Subject {start}",
                            ["CONVERSATION TITLE"] = $"Title {start}",
                            ["FOLDER"] = "inbox",
                            ["FROM"] = "Alice Example",
                            ["TO"] = "Bob Example",
                            ["SENDER PROFILE URL"] = "https://www.linkedin.com/in/alice",
                            ["RECIPIENT PROFILE URLS"] = "https://www.linkedin.com/in/bob",
                            ["ATTACHMENTS"] = "",
                            ["CONTENT"] = $"Message {start}",
                        },
                    },
                },
            },
            ["paging"] = new Dictionary<string, object?>
            {
                ["links"] = nextStart is null
                    ? Array.Empty<object>()
                    : new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["rel"] = "next",
                            ["href"] = $"https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=INBOX&start={nextStart}",
                        },
                    },
            },
        };

        return JsonSerializer.Serialize(payload);
    }
}
