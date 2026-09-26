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
    public async Task RunAsync_ResumeMode_ContinuesStoredIncrementalBaseline()
    {
        // Seed a faulted incremental run whose first page has no records at or after its baseline.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = DateTime.ParseAsUtc("2026-06-01T12:00:00Z");
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, "2026-06-01T09:00:00Z")),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await firstWorker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Incremental, fromTimestampUtc: baselineUtc);
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);
        var firstDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(firstRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(baselineUtc, firstDetails.FromTimestampUtc);
        Assert.Equal(1, firstDetails.LastCompletedPageNumber);
        Assert.Equal(1, firstDetails.NextStart);

        // Resume at the saved cursor and retain only the message newer than the persisted baseline.
        var resumeWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, 2, "2026-06-01T11:00:00Z", "2026-06-01T13:00:00Z")),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var resumedRunId = await resumeWorker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Resume, resumeRunId: runId);

        // The same run should complete without importing records older than its original baseline.
        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task RunAsync_IncrementalInboxMode_FiltersEveryPageByMessageTimestamp()
    {
        // The page order is not chronological, so match qualifying messages within every downloaded page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = DateTime.ParseAsUtc("2026-06-01T10:00:00Z");
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, "2026-06-01T09:00:00Z", "2026-06-01T10:00:00Z")),
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, 2, "2026-06-02T09:00:00Z", "2026-05-30T09:00:00Z")),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Inbox, ImportMode.Incremental, fromTimestampUtc: fromTimestampUtc);

        // Both pages are scanned and only records on or after the exact UTC timestamp are imported.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(2, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task RunAsync_IncrementalConnectionsMode_IncludesTheWholeBaselineDay()
    {
        // Connected On has date-only precision, so the baseline day is intentionally included.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = DateTime.ParseAsUtc("2026-05-20T16:00:00Z");
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(
                    "https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=CONNECTIONS&start=1",
                    ("https://www.linkedin.com/in/older", "19 May 2026"),
                    ("https://www.linkedin.com/in/baseline-day", "20 May 2026"),
                    ("https://www.linkedin.com/in/newer", "21 May 2026"))),
                (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(null,
                    ("https://www.linkedin.com/in/second-baseline-day", "20 May 2026"),
                    ("https://www.linkedin.com/in/oldest", "18 May 2026"))),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Connections, ImportMode.Incremental, fromTimestampUtc: fromTimestampUtc);

        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(3, await fixture.Repository.CountAsync("LinkedInConnection"));
    }

    private static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var pageClient = new LinkedInDmaPageClient(client);
        return new LinkedInImportWorker(repository, pageClient, Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }), NullLogger<LinkedInImportWorker>.Instance);
    }

    private static string CreateLinkedInConnectionsPage(string profileUrl, string? nextHref = null)
        => CreateLinkedInConnectionsPageWithRows(nextHref, (profileUrl, "20 May 2026"));

    private static string CreateLinkedInConnectionsPageWithRows(string? nextHref, params (string ProfileUrl, string ConnectedOn)[] connections)
    {
        var payload = new Dictionary<string, object?>
        {
            ["elements"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["snapshotData"] = connections.Select(connection =>
                        new Dictionary<string, object?>
                        {
                            ["URL"] = connection.ProfileUrl,
                            ["First Name"] = "Alice",
                            ["Last Name"] = "Example",
                            ["Connected On"] = connection.ConnectedOn,
                        }).ToArray(),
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

    private static string CreateLinkedInInboxPageWithDates(int start, int? nextStart, params string[] dates)
    {
        var payload = new Dictionary<string, object?>
        {
            ["elements"] = new[]
            {
                new Dictionary<string, object?>
                {
                    ["snapshotData"] = dates.Select((date, index) =>
                        new Dictionary<string, object?>
                        {
                            ["CONVERSATION ID"] = $"conversation-{start}-{index}",
                            ["DATE"] = date,
                            ["SUBJECT"] = $"Subject {start}-{index}",
                            ["CONVERSATION TITLE"] = $"Title {start}-{index}",
                            ["FOLDER"] = "inbox",
                            ["FROM"] = "Alice Example",
                            ["TO"] = "Bob Example",
                            ["SENDER PROFILE URL"] = "https://www.linkedin.com/in/alice",
                            ["RECIPIENT PROFILE URLS"] = "https://www.linkedin.com/in/bob",
                            ["ATTACHMENTS"] = "",
                            ["CONTENT"] = $"Message {start}-{index}",
                        }).ToArray(),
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
