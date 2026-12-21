using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

public sealed class LinkedInImportWorkerTests
{
    [Fact]
    public async Task RunAsync_WithoutCompletedRun_ImportsAllRecords()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, "2024-06-01T12:00:00Z")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        var runId = await worker.RunAsync(LinkedInImportResource.Inbox);

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
        var run = await fixture.LoadRunAsync(runId);
        Assert.Equal("Completed", run.State);
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Null(details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_InboxFiltersEveryPageByMessageTimestamp()
    {
        // The page order is not chronological, so match qualifying messages within every downloaded page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = await SeedCompletedRunAsync(fixture, LinkedInImportResource.Inbox);
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1,
                    fromTimestampUtc.AddHours(-1).ToString("O"), fromTimestampUtc.AddHours(1).ToString("O"))),
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, 2,
                    fromTimestampUtc.AddDays(1).ToString("O"), fromTimestampUtc.AddDays(-1).ToString("O"))),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Inbox);

        // Both pages are scanned and only records on or after the exact UTC timestamp are imported.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal("Import", run.Operation);
        Assert.Equal("LinkedInMessage", run.Type);
        Assert.Equal(2, await fixture.Repository.CountAsync("LinkedInMessage"));
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(2, details.ImportedItemCount);
        Assert.Equal(fromTimestampUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_InboxUsesGreatestSourceTimestampAcrossUnorderedPagesInclusively()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        const string newest = "2026-05-20T12:00:00Z";
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, newest)),
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, null, "2026-05-18T12:00:00Z")),
            (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var firstRun = await fixture.LoadRunAsync(await firstWorker.RunFullAsync(LinkedInImportResource.Inbox));
        var firstDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(firstRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(new DateTime(2026, 5, 20, 12, 0, 0, DateTimeKind.Utc), firstDetails.MaxSourceTimestampUtc);

        var secondWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(3, null, newest, "2026-05-19T12:00:00Z")),
            (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var secondRun = await fixture.LoadRunAsync(await secondWorker.RunAsync(LinkedInImportResource.Inbox));
        var secondDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(secondRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(secondDetails);
        Assert.Equal(firstDetails.MaxSourceTimestampUtc, secondDetails.IncrementalBaselineUtc);
        Assert.Equal(firstDetails.MaxSourceTimestampUtc, secondDetails.MaxSourceTimestampUtc);
        Assert.Equal(3, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task ImportLinkedInFullAsync_AppliesFilterInUtc()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var handler = ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1,
                "2024-06-01T11:59:59Z", "2024-06-01T12:00:00Z", "2024-06-01T13:00:00Z")),
            (HttpStatusCode.NotFound, """{"message":"no data found"}"""));
        var service = new ImportService(
            () => throw new InvalidOperationException("The Microsoft worker factory is not used in this test."),
            () => CreateLinkedInWorker(fixture.ImportRepository, handler),
            NullLogger<ImportService>.Instance);

        await service.ImportLinkedInFullAsync(LinkedInImportResource.Inbox,
            "sentAtUtc GE 2024-06-01T13:00:00+01:00 AND sentAtUtc GT 2024-06-01T11:59:59Z AND sentAtUtc LT 2024-06-01T12:00:01Z AND sentAtUtc LE 2024-06-01T12:00:00Z AND sentAtUtc EQ 2024-06-01T12:00:00Z");

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task RunFullAsync_ConnectionsAppliesDateOnlyFilterArgument()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(null,
                    ("https://www.linkedin.com/in/older", "31 May 2024"),
                    ("https://www.linkedin.com/in/matching", "01 Jun 2024"),
                    ("https://www.linkedin.com/in/newer", "02 Jun 2024"))),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        await worker.RunFullAsync(LinkedInImportResource.Connections, "connectedOn LE 2024-06-01");

        Assert.Equal(2, await fixture.Repository.CountAsync("LinkedInConnection"));
    }

    [Fact]
    public async Task ImportLinkedInAsync_CombinesFilterWithIncrementalBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedRunAsync(fixture, LinkedInImportResource.Inbox);
        var handler = ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1,
                baselineUtc.AddHours(-1).ToString("O"),
                baselineUtc.AddHours(1).ToString("O"),
                baselineUtc.AddHours(3).ToString("O"))),
            (HttpStatusCode.NotFound, """{"message":"no data found"}"""));
        var service = new ImportService(
            () => throw new InvalidOperationException("The Microsoft worker factory is not used in this test."),
            () => CreateLinkedInWorker(fixture.ImportRepository, handler),
            NullLogger<ImportService>.Instance);

        await service.ImportLinkedInAsync(LinkedInImportResource.Inbox, $"sentAtUtc le {baselineUtc.AddHours(2):O}");

        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
    }

    [Fact]
    public async Task RunFullAsync_RejectsFilterForAnotherResource()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            worker.RunFullAsync(LinkedInImportResource.Connections, "sentAtUtc ge 2024-06-01T00:00:00Z"));
    }

    [Fact]
    public async Task RunFullAsync_RejectsFilterPropertyWithDifferentCasing()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            worker.RunFullAsync(LinkedInImportResource.Connections, "ConnectedOn ge 2024-06-01"));
    }

    [Fact]
    public async Task RunAsync_ConnectionsIncludesTheWholeBaselineDay()
    {
        // Connected On has date-only precision, so the baseline day is intentionally included.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = await SeedCompletedRunAsync(fixture, LinkedInImportResource.Connections);
        string olderDate = fromTimestampUtc.AddDays(-1).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string baselineDate = fromTimestampUtc.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string newerDate = fromTimestampUtc.AddDays(1).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string oldestDate = fromTimestampUtc.AddDays(-2).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(
                    "https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=CONNECTIONS&start=1",
                    ("https://www.linkedin.com/in/older", olderDate),
                    ("https://www.linkedin.com/in/baseline-day", baselineDate),
                    ("https://www.linkedin.com/in/newer", newerDate))),
                (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(null,
                    ("https://www.linkedin.com/in/second-baseline-day", baselineDate),
                    ("https://www.linkedin.com/in/oldest", oldestDate))),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var runId = await worker.RunAsync(LinkedInImportResource.Connections);

        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(3, await fixture.Repository.CountAsync("LinkedInConnection"));
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(fromTimestampUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_ConnectionsRetainsEntireMaximumSourceDate()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(null, ("https://www.linkedin.com/in/first", "20 May 2026"))),
            (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var firstRun = await fixture.LoadRunAsync(await firstWorker.RunFullAsync(LinkedInImportResource.Connections));
        var firstDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(firstRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(new DateTime(2026, 5, 20, 0, 0, 0, DateTimeKind.Utc), firstDetails.MaxSourceTimestampUtc);

        var secondWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInConnectionsPageWithRows(null,
                ("https://www.linkedin.com/in/second", "20 May 2026"),
                ("https://www.linkedin.com/in/older", "19 May 2026"))),
            (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var secondRun = await fixture.LoadRunAsync(await secondWorker.RunAsync(LinkedInImportResource.Connections));
        var secondDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(secondRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(secondDetails);
        Assert.Equal(firstDetails.MaxSourceTimestampUtc, secondDetails.IncrementalBaselineUtc);
        Assert.Equal(2, await fixture.Repository.CountAsync("LinkedInConnection"));
    }

    [Fact]
    public async Task RunFullAsync_HappyPath_CompletesRunAndWritesData()
    {
        // Create an isolated raw database and a page sequence with one successful payload.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        var runId = await worker.RunFullAsync(LinkedInImportResource.Connections);

        // The run should complete and produce one raw connection row.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal("LinkedInConnection", run.Type);
        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInConnection"));
    }

    [Fact]
    public async Task RunFullAsync_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        // Arrange a successful first page followed by a fault so we can inspect the saved checkpoint.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice", "https://www.linkedin.com/in/alice?page=1")),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await worker.RunFullAsync(LinkedInImportResource.Connections);

        // The checkpoint should still describe the last completed page when the run faults.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal(1, details.NextStart);
    }

    [Fact]
    public async Task ResumeAsync_ContinuesStoredIncrementalBaseline()
    {
        // Seed a faulted incremental run whose first page has no records at or after its baseline.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedRunAsync(fixture, LinkedInImportResource.Inbox);
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, baselineUtc.AddHours(-3).ToString("O"))),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await firstWorker.RunAsync(LinkedInImportResource.Inbox, $"sentAtUtc ge {baselineUtc:O}");
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);
        var firstDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(firstRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(baselineUtc, firstDetails.IncrementalBaselineUtc);
        Assert.Equal($"sentAtUtc ge {baselineUtc:O}", firstDetails.Filter);
        Assert.Equal(1, firstDetails.LastCompletedPageNumber);
        Assert.Equal(1, firstDetails.NextStart);

        // Resume at the saved cursor and retain only the message newer than the persisted baseline.
        var resumeWorker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, 2,
                    baselineUtc.AddHours(-1).ToString("O"), baselineUtc.AddHours(1).ToString("O"))),
                (HttpStatusCode.NotFound, "{\"message\":\"no data found\"}")));

        var resumedRunId = await resumeWorker.ResumeAsync(LinkedInImportResource.Inbox, resumeRunId: runId);

        // The same run should complete without importing records older than its original baseline.
        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(1, await fixture.Repository.CountAsync("LinkedInMessage"));
        var resumedDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(resumedRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(resumedDetails);
        Assert.Equal(baselineUtc, resumedDetails.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task ResumeAsync_PreservesSourceMaximumAndOriginalBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedRunAsync(fixture, LinkedInImportResource.Inbox);
        var firstTimestamp = baselineUtc.AddHours(1);
        var secondTimestamp = baselineUtc.AddHours(2);
        var firstWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(0, 1, firstTimestamp.ToString("O"))),
            (HttpStatusCode.InternalServerError, """{"message":"boom"}""")));

        var runId = await firstWorker.RunAsync(LinkedInImportResource.Inbox);
        var faulted = await fixture.LoadRunAsync(runId);
        Assert.Equal("Faulted", faulted.State);
        var firstDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(faulted.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(baselineUtc, firstDetails.IncrementalBaselineUtc);
        Assert.Equal(firstTimestamp, firstDetails.MaxSourceTimestampUtc);

        var resumeWorker = CreateLinkedInWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreateLinkedInInboxPageWithDates(1, null, secondTimestamp.ToString("O"))),
            (HttpStatusCode.NotFound, """{"message":"no data found"}""")));
        var resumed = await fixture.LoadRunAsync(await resumeWorker.ResumeAsync(LinkedInImportResource.Inbox, resumeRunId: runId));
        var resumedDetails = JsonSerializer.Deserialize<LinkedInImportDetails>(resumed.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(resumedDetails);
        Assert.Equal(baselineUtc, resumedDetails.IncrementalBaselineUtc);
        Assert.Equal(1, firstDetails.ImportedItemCount);
        Assert.Equal(2, resumedDetails.ImportedItemCount);
        Assert.Equal(secondTimestamp, resumedDetails.MaxSourceTimestampUtc);
    }

    private static async Task<DateTime> SeedCompletedRunAsync(RawDatabaseFixture fixture, LinkedInImportResource resource)
    {
        var worker = CreateLinkedInWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"elements":[],"paging":{"links":[]}}""")));
        var run = await fixture.LoadRunAsync(await worker.RunFullAsync(resource));
        Assert.Equal("Completed", run.State);
        var details = JsonSerializer.Deserialize<LinkedInImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        await fixture.ImportRepository.UpdateRunAsync(run.Id, run.State,
            JsonSerializer.Serialize(details with { MaxSourceTimestampUtc = run.CreatedAtUtc }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), null);
        return run.CreatedAtUtc;
    }

    private static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var pageClient = new LinkedInDmaPageClient(client);
        return new LinkedInImportWorker(repository, pageClient,
            Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }), NullLogger<LinkedInImportWorker>.Instance);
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
