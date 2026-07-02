using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Tests.Import;
public sealed class MicrosoftDirectImportWorkerTests
{
    [Fact]
    public async Task RunAsync_HappyPath_CompletesRunAndWritesData()
    {
        // Build an isolated raw database and a single successful Graph page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository, ImportTestSupport.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))), out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        // Confirm the run completed and that the raw contact row was written.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Null(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task RunAsync_FaultPath_MarksRunFaultedAndStopsProcessing()
    {
        // Arrange a successful first page followed by a fault on the next page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        // The first page should persist, but the run must end faulted.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Faulted", run.State);
        Assert.NotNull(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task RunAsync_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        // Keep the same fault pattern and inspect the persisted checkpoint payload.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")), out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        // The checkpoint should still point at the last durable good page.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal("https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2", details.ContinuationToken);
    }

    [Fact]
    public async Task RunAsync_ResumeMode_ContinuesStoredPayload()
    {
        // Seed a faulted run so resume has a persisted token to continue from.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var firstWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);

        var runId = await firstWorker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);

        // Resume from the saved checkpoint and verify the worker finishes the remaining page.
        var resumeWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-2"))), out _);

        var resumedRunId = await resumeWorker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Resume, resumeRunId: runId);

        // The same run id should complete and now contain both contact rows.
        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(2, await fixture.Repository.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task RunAsync_IncrementalMode_UsesProvidedTimestampCutoff()
    {
        // Start from an explicit incremental baseline and capture the outgoing Graph URL.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = DateTime.ParseAsUtc("2026-06-01T10:00:00Z");
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Incremental, fromTimestampUtc: fromTimestampUtc);

        // Validate both the request URL and the persisted filter metadata.
        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"lastModifiedDateTime ge {fromTimestampUtc:O}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal($"lastModifiedDateTime ge {fromTimestampUtc:O}", details.Filter);
    }

    [Fact]
    public async Task RunAsync_FullMode_UsesProvidedFilterAndSelect()
    {
        // Confirm full-mode overrides are carried through into the request and run details.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        const string filter = "displayName eq 'Alice'";
        const string select = "id,displayName";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full, filter: filter, select: select);

        // The Graph URL and stored details should both reflect the explicit overrides.
        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"$filter={filter}", requestedUri);
        Assert.Contains($"$select={select}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(select, details.Select);
    }

    [Fact]
    public async Task RunAsync_FullCalendarMode_UsesProvidedStartAndEndRange()
    {
        // Build a calendar request with explicit bounds so the slice math stays visible.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var startDateTimeUtc = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");
        var endDateTimeUtc = DateTime.ParseAsUtc("2026-01-15T23:59:59Z");
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Calendar, DirectImportMode.Full, startDateTimeUtc: startDateTimeUtc, endDateTimeUtc: endDateTimeUtc);

        // The outgoing request and persisted details should preserve the requested time window.
        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"startDateTime={startDateTimeUtc:O}", requestedUri);
        Assert.Contains($"endDateTime={endDateTimeUtc:O}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(startDateTimeUtc.ToString("O"), details.StartDateTime);
        Assert.Equal(endDateTimeUtc.ToString("O"), details.EndDateTime);
    }

    [Fact]
    public async Task RunAsync_CalendarCheckpoint_StoresCompositeContinuationTokenWithoutSliceFields()
    {
        // Force a calendar nextLink so the worker persists the composite token rather than a plain URL.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ImportTestSupport.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1", "https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")), out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Calendar, DirectImportMode.Full);

        // The stored continuation token should carry the overall window and current slice metadata.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.StartsWith("https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2|start=", details.ContinuationToken);
        Assert.Contains("&end=", details.ContinuationToken);
        Assert.Contains("&sliceStart=", details.ContinuationToken);
        Assert.Contains("&sliceEnd=", details.ContinuationToken);
    }

    private static MicrosoftDirectImportWorker CreateMicrosoftWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler, out RequestRecorder recorder)
    {
        recorder = new RequestRecorder();
        var client = new HttpClient(new RecordingHandler(handler, recorder));
        var pageClient = new MicrosoftGraphPageClient(client, NullLogger<MicrosoftGraphPageClient>.Instance);
        var options = Options.Create(new MicrosoftConnectorOptions { TenantId = "tenant-id", UserId = "user@example.com" });
        return new MicrosoftDirectImportWorker(repository, pageClient, options, NullLogger<MicrosoftDirectImportWorker>.Instance);
    }

    private static string CreateMicrosoftContactsPage(string contactId, string? nextLink = null)
    {
        var contacts = new[]
        {
            new Dictionary<string, object?>
            {
                ["id"] = contactId,
                ["displayName"] = $"Display {contactId}",
                ["changeKey"] = "ck",
                ["createdDateTime"] = "2026-06-01T00:00:00Z",
                ["lastModifiedDateTime"] = "2026-06-01T00:00:00Z",
            },
        };

        var payload = new Dictionary<string, object?>
        {
            ["value"] = contacts,
        };

        if (nextLink is not null)
        {
            payload["@odata.nextLink"] = nextLink;
        }

        return JsonSerializer.Serialize(payload);
    }

    private sealed class RequestRecorder
    {
        public List<string> RequestUris { get; } = [];
    }

    private sealed class RecordingHandler(HttpMessageHandler innerHandler, RequestRecorder recorder) : DelegatingHandler(innerHandler)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            recorder.RequestUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return base.SendAsync(request, cancellationToken);
        }
    }
}