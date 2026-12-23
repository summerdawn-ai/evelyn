using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

public sealed class MicrosoftImportWorkerTests
{
    [Fact]
    public async Task RunAsync_CombinesCallerFilterWithDerivedBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedContactsRunAsync(fixture);
        const string filter = "displayName eq 'Alice'";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftResource.Contacts, filter: filter);

        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"lastModifiedDateTime ge {baselineUtc:O}", requestedUri);
        Assert.Contains(filter, requestedUri);
        Assert.Contains(" and ", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(baselineUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_WithoutCompletedRun_UsesCallerFilterWithoutBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        const string filter = "displayName eq 'Alice'";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);

        var runId = await worker.RunAsync(MicrosoftResource.Contacts, filter: filter);

        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains(filter, requestedUri);
        Assert.DoesNotContain("lastModifiedDateTime ge", requestedUri);
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Null(details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_ParenthesizesCallerFilterBeforeAddingBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedContactsRunAsync(fixture);
        const string filter = "displayName eq 'Alice' or displayName eq 'Bob'";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);

        await worker.RunAsync(MicrosoftResource.Contacts, filter: filter);

        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains($"({filter}) and lastModifiedDateTime ge {baselineUtc:O}", requestedUri);
    }

    [Theory]
    [InlineData(MicrosoftResource.Contacts)]
    [InlineData(MicrosoftResource.Email)]
    public async Task RunAsync_UsesGreatestImportedSourceTimestampAcrossPagesAndCarriesItThroughEmptyRuns(MicrosoftResource resource)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var newestUtc = new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Utc);
        var olderUtc = newestUtc.AddDays(-2);
        string endpoint = resource == MicrosoftResource.Email ? "messages" : "contacts";
        string page2 = $"https://graph.microsoft.com/v1.0/users/user@example.com/{endpoint}?page=2";
        string CreatePage(string id, DateTime timestamp, string? next = null) =>
            JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["value"] = new[] { new { id, lastModifiedDateTime = timestamp.ToString("O") } },
                ["@odata.nextLink"] = next,
            });
        var firstWorker = CreateMicrosoftWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(
            (HttpStatusCode.OK, CreatePage("newest", newestUtc, page2)),
            (HttpStatusCode.OK, CreatePage("older", olderUtc))), out _);

        var firstRun = await fixture.LoadRunAsync(await firstWorker.RunFullAsync(resource));
        var firstDetails = JsonSerializer.Deserialize<MicrosoftImportDetails>(firstRun.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal("Import", firstRun.Operation);
        Assert.Equal(resource == MicrosoftResource.Email ? "MicrosoftEmail" : "MicrosoftContact", firstRun.Type);
        Assert.Equal(2, firstDetails.ImportedItemCount);
        Assert.Equal(newestUtc, firstDetails.MaxSourceTimestampUtc);

        var emptyWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);
        var emptyRun = await fixture.LoadRunAsync(await emptyWorker.RunAsync(resource));
        var emptyDetails = JsonSerializer.Deserialize<MicrosoftImportDetails>(emptyRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(emptyDetails);
        Assert.Equal(0, emptyDetails.ImportedItemCount);
        Assert.True(emptyRun.UpdatedAtUtc >= emptyRun.CreatedAtUtc);
        Assert.Contains($"lastModifiedDateTime ge {newestUtc:O}", Uri.UnescapeDataString(Assert.Single(recorder.RequestUris)));
        Assert.Equal(newestUtc, emptyDetails.IncrementalBaselineUtc);
        Assert.Equal(newestUtc, emptyDetails.MaxSourceTimestampUtc);
    }

    [Fact]
    public async Task RunAsync_CalendarKeepsEventsOlderThanBaselineLastModified()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = await SeedCompletedCalendarRunAsync(fixture);
        var eventStartUtc = DateTime.UtcNow.AddDays(-5);
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK,
                CreateCalendarPage("old-future-event", eventStartUtc, fromTimestampUtc.AddYears(-1)))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftResource.Calendar);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal("MicrosoftEvent", run.Type);
        Assert.Null(details.Filter);
        Assert.Equal(fromTimestampUtc, details.IncrementalBaselineUtc);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftEvent"));
        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.DoesNotContain("$filter=", requestedUri);
        Assert.Contains($"startDateTime={fromTimestampUtc.AddDays(-30):O}", requestedUri);
    }

    [Fact]
    public async Task RunAsync_CalendarFilterSetsWindowWithoutDiscardingOldReturnedEvents()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedCalendarRunAsync(fixture);
        var startUtc = baselineUtc.AddDays(-5);
        var endUtc = baselineUtc.AddDays(1);
        string filter = $"startAtUtc gt {startUtc:O} and endAtUtc lt {endUtc:O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK,
                CreateCalendarPage("old-future-event", startUtc.AddDays(1), baselineUtc.AddYears(-1)))), out var recorder);

        var runId = await worker.RunAsync(MicrosoftResource.Calendar, filter: filter);

        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains($"startDateTime={startUtc:O}", requestedUri);
        Assert.Contains($"endDateTime={endUtc:O}", requestedUri);
        Assert.DoesNotContain("$filter=", requestedUri);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftEvent"));
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(baselineUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunAsync_CalendarFilterBeforeOverlap_UsesOverlapStart()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedCalendarRunAsync(fixture);
        string filter = $"startAtUtc gt {baselineUtc.AddDays(-365):O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);

        var runId = await worker.RunAsync(MicrosoftResource.Calendar, filter: filter);

        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains($"startDateTime={baselineUtc.AddDays(-30):O}", requestedUri);
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(baselineUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task RunFullAsync_HappyPath_CompletesRunAndWritesData()
    {
        // Build an isolated raw database and a single successful Graph page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))), out _);

        var runId = await worker.RunFullAsync(MicrosoftResource.Contacts);

        // Confirm the run completed and that the raw contact row was written.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Null(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task RunFullAsync_FaultPath_MarksRunFaultedAndStopsProcessing()
    {
        // Arrange a successful first page followed by a fault on the next page.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);

        var runId = await worker.RunFullAsync(MicrosoftResource.Contacts);

        // The first page should persist, but the run must end faulted.
        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Faulted", run.State);
        Assert.NotNull(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.Repository.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task RunFullAsync_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        // Keep the same fault pattern and inspect the persisted checkpoint payload.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")), out _);

        var runId = await worker.RunFullAsync(MicrosoftResource.Contacts);

        // The checkpoint should still point at the last durable good page.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal("https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2", details.ContinuationToken);
    }

    [Fact]
    public async Task RunFullAsync_UsesProvidedFilterAndSelect()
    {
        // Confirm full-mode overrides are carried through into the request and run details.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        const string filter = "displayName eq 'Alice'";
        const string select = "id,displayName";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunFullAsync(MicrosoftResource.Contacts, filter: filter, select: select);

        // The Graph URL and stored details should both reflect the explicit overrides.
        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"$filter={filter}", requestedUri);
        Assert.Contains($"$select={select}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(select, details.Select);
    }

    [Fact]
    public async Task RunFullAsync_CalendarParsesFilterIntoCalendarWindow()
    {
        // Express the requested window through the same filter input used by other Microsoft imports.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var startUtc = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");
        var endUtc = DateTime.ParseAsUtc("2026-01-15T23:59:59Z");
        string filter = $"startAtUtc gt {startUtc:O} and endAtUtc lt {endUtc:O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateCalendarPage("event-1", startUtc, endUtc))),
            out var recorder);

        var runId = await worker.RunFullAsync(MicrosoftResource.Calendar, filter: filter);

        // The calendar API receives a window, while the checkpoint retains only the caller-supplied filter.
        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"startDateTime={startUtc:O}", requestedUri);
        Assert.Contains($"endDateTime={endUtc:O}", requestedUri);
        Assert.DoesNotContain("$filter=", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
    }

    [Fact]
    public async Task RunFullAsync_CalendarDefaultsAnOmittedFilterBound()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var endUtc = DateTime.ParseAsUtc("2026-01-15T23:59:59Z");
        string filter = $"endAtUtc lt {endUtc:O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            CreateEmptyCalendarPages(4),
            out var recorder);

        var runId = await worker.RunFullAsync(MicrosoftResource.Calendar, filter: filter);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(4, recorder.RequestUris.Count);
        string newestSliceUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"endDateTime={endUtc:O}", newestSliceUri);
        string oldestSliceUri = Uri.UnescapeDataString(recorder.RequestUris[^1]);
        Assert.Contains($"startDateTime={endUtc.AddDays(-7300):O}", oldestSliceUri);
    }

    [Fact]
    public async Task RunFullAsync_CalendarDefaultsOmittedEndBoundToToday()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var startUtc = DateTime.UtcNow.AddDays(-10);
        string filter = $"startAtUtc gt {startUtc:O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);

        var runId = await worker.RunFullAsync(MicrosoftResource.Calendar, filter: filter);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains($"startDateTime={startUtc:O}", requestedUri);
        string endValue = requestedUri.Split("endDateTime=", StringSplitOptions.None)[1].Split('&')[0];
        var requestedEndUtc = DateTime.ParseAsUtc(endValue);
        Assert.Equal(TimeSpan.FromTicks(TimeSpan.TicksPerDay - 1), requestedEndUtc.TimeOfDay);
    }

    [Theory]
    [InlineData("subject eq 'event'")]
    [InlineData("startAtUtc lt 2026-01-01T00:00:00Z")]
    [InlineData("startAtUtc gt invalid")]
    [InlineData("startAtUtc gt 2026-01-01T00:00:00Z or endAtUtc lt 2026-01-02T00:00:00Z")]
    [InlineData("StartAtUtc gt 2026-01-01T00:00:00Z")]
    [InlineData("EndAtUtc lt 2026-01-02T00:00:00Z")]
    [InlineData("start gt 2026-01-01T00:00:00Z")]
    [InlineData("end lt 2026-01-02T00:00:00Z")]
    public async Task RunFullAsync_CalendarRejectsUnsupportedFilter(string filter)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            CreateEmptyCalendarPages(4), out _);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            worker.RunFullAsync(MicrosoftResource.Calendar, filter: filter));
    }

    [Fact]
    public async Task RunFullAsync_CalendarLeavesFilterNullWhenOmitted()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            CreateEmptyCalendarPages(4), out _);

        var runId = await worker.RunFullAsync(MicrosoftResource.Calendar);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Null(details.Filter);
    }

    [Fact]
    public async Task RunFullAsync_CalendarCheckpointStoresCompositeContinuationTokenWithoutSliceFields()
    {
        // Force a calendar nextLink so the worker persists the composite token rather than a plain URL.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1", "https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")), out _);

        var runId = await worker.RunFullAsync(MicrosoftResource.Calendar);


        // The stored continuation token should carry the overall window and current slice metadata.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.StartsWith("https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2|start=", details.ContinuationToken);
        Assert.Contains("&end=", details.ContinuationToken);
        Assert.Contains("&sliceStart=", details.ContinuationToken);
        Assert.Contains("&sliceEnd=", details.ContinuationToken);
    }

    [Fact]
    public async Task ResumeAsync_ContinuesStoredPayload()
    {
        // Seed a faulted run so resume has a persisted token to continue from.
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var firstWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);

        var runId = await firstWorker.RunFullAsync(MicrosoftResource.Contacts);
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);
        var firstDetails = JsonSerializer.Deserialize<MicrosoftImportDetails>(firstRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(firstDetails);
        Assert.Equal(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc), firstDetails.MaxSourceTimestampUtc);

        // Resume from the saved checkpoint and verify the worker finishes the remaining page.
        var resumeWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-2"))), out _);

        var resumedRunId = await resumeWorker.ResumeAsync(MicrosoftResource.Contacts, resumeRunId: runId);

        // The same run id should complete and now contain both contact rows.
        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(2, await fixture.Repository.CountAsync("MicrosoftContact"));
        var resumedDetails = JsonSerializer.Deserialize<MicrosoftImportDetails>(resumedRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(resumedDetails);
        Assert.Equal(1, firstDetails.ImportedItemCount);
        Assert.Equal(2, resumedDetails.ImportedItemCount);
        Assert.Equal(firstDetails.MaxSourceTimestampUtc, resumedDetails.MaxSourceTimestampUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResumeAsync_FinalPageCommitted_CompletesWithoutAnotherRequest(bool emptyPage)
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        string page = emptyPage ? """{"value":[]}""" : CreateMicrosoftContactsPage("contact-1");
        var worker = CreateMicrosoftWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, page)), out _);

        // Interrupt only the separate completion update, leaving the committed checkpoint intact.
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER RejectCompletion BEFORE UPDATE ON Run WHEN NEW.State = 'Completed'
            BEGIN SELECT RAISE(ABORT, 'interrupted completion'); END;
            """;
        await command.ExecuteNonQueryAsync();
        await Assert.ThrowsAsync<SqliteException>(() => worker.RunFullAsync(MicrosoftResource.Contacts));
        command.CommandText = "DROP TRIGGER RejectCompletion";
        await command.ExecuteNonQueryAsync();

        var run = await fixture.ImportRepository.LoadLatestRunAsync("MicrosoftContact", ["Running"]);
        Assert.NotNull(run);
        var resumeWorker = CreateMicrosoftWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(), out var recorder);
        var resumedRunId = await resumeWorker.ResumeAsync(MicrosoftResource.Contacts, run.Id);

        Assert.Empty(recorder.RequestUris);
        Assert.Equal(run.Id, resumedRunId);
        var completed = await fixture.LoadRunAsync(run.Id);
        Assert.Equal("Completed", completed.State);
        Assert.Equal(run.DetailsJson, completed.DetailsJson);
    }

    [Fact]
    public async Task ResumeAsync_CommittedPageWithoutCursorOrFinalMarker_RejectsResume()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var run = await fixture.ImportRepository.CreateRunAsync("MicrosoftContact",
            """{"userId":"user@example.com","select":"id","lastCompletedPageNumber":1}""");
        var worker = CreateMicrosoftWorker(fixture.ImportRepository, ClientFixture.CreateSequenceHandler(), out var recorder);

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.ResumeAsync(MicrosoftResource.Contacts, run.Id));
        Assert.Empty(recorder.RequestUris);
    }

    [Fact]
    public async Task ResumeAsync_RebuildsIncrementalFilterFromStoredFilterAndBaseline()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var baselineUtc = await SeedCompletedContactsRunAsync(fixture);
        const string filter = "displayName eq 'Alice'";
        var firstWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);

        var runId = await firstWorker.RunAsync(MicrosoftResource.Contacts, filter: filter);

        var faultedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(faultedRun);
        Assert.Equal("Faulted", faultedRun.State);

        var resumeWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))), out var recorder);
        var resumedRunId = await resumeWorker.ResumeAsync(MicrosoftResource.Contacts, resumeRunId: runId);

        Assert.Equal(runId, resumedRunId);
        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        Assert.Contains($"lastModifiedDateTime ge {baselineUtc:O}", requestedUri);
        Assert.Contains(filter, requestedUri);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(resumedRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(baselineUtc, details.IncrementalBaselineUtc);
    }

    [Fact]
    public async Task ResumeAsync_CalendarRetainsOriginalImplicitEndAfterDayChanges()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var startUtc = DateTime.UtcNow.AddDays(-5);
        string filter = $"startAtUtc gt {startUtc:O}";
        var firstWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")), out _);
        var runId = await firstWorker.RunFullAsync(MicrosoftResource.Calendar, filter: filter);
        var faultedRun = await fixture.LoadRunAsync(runId);
        Assert.Equal("Faulted", faultedRun.State);

        var originalDay = DateTime.UtcNow.AddDays(-1);
        await using (var connection = new SqliteConnection($"Data Source={Path.Combine(fixture.DirectoryPath, "raw.db")};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Run SET CreatedAtUtc = $created_at_utc WHERE Id = $id";
            command.Parameters.AddWithValue("$created_at_utc", originalDay.ToString("O"));
            command.Parameters.AddWithValue("$id", runId.ToString("D"));
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        var resumeWorker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out var recorder);
        await resumeWorker.ResumeAsync(MicrosoftResource.Calendar, resumeRunId: runId);

        string requestedUri = Uri.UnescapeDataString(Assert.Single(recorder.RequestUris));
        var originalEnd = DateTime.SpecifyKind(originalDay.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
        Assert.Contains($"startDateTime={startUtc:O}", requestedUri);
        Assert.Contains($"endDateTime={originalEnd:O}", requestedUri);

        var resumedRun = await fixture.LoadRunAsync(runId);
        var resumedDetails = JsonSerializer.Deserialize<MicrosoftImportDetails>(resumedRun.DetailsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(resumedDetails);
        Assert.Equal(filter, resumedDetails.Filter);
        Assert.Equal(originalDay, resumedRun.CreatedAtUtc);
    }

    private static async Task<DateTime> SeedCompletedContactsRunAsync(RawDatabaseFixture fixture)
    {
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out _);
        var run = await fixture.LoadRunAsync(await worker.RunFullAsync(MicrosoftResource.Contacts));
        Assert.Equal("Completed", run.State);
        var details = JsonSerializer.Deserialize<MicrosoftImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(details);
        await fixture.ImportRepository.UpdateRunAsync(run.Id, run.State,
            JsonSerializer.Serialize(details with { MaxSourceTimestampUtc = run.CreatedAtUtc }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), null);
        return run.CreatedAtUtc;
    }

    private static async Task<DateTime> SeedCompletedCalendarRunAsync(RawDatabaseFixture fixture)
    {
        var startUtc = DateTime.UtcNow.AddDays(-1);
        string filter = $"startAtUtc gt {startUtc:O} and endAtUtc lt {startUtc.AddDays(1):O}";
        var worker = CreateMicrosoftWorker(fixture.ImportRepository,
            ClientFixture.CreateSequenceHandler((HttpStatusCode.OK, """{"value":[]}""")), out _);
        var run = await fixture.LoadRunAsync(await worker.RunFullAsync(MicrosoftResource.Calendar, filter: filter));
        Assert.Equal("Completed", run.State);
        return run.CreatedAtUtc;
    }

    private static MicrosoftImportWorker CreateMicrosoftWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler, out RequestRecorder recorder)
    {
        recorder = new RequestRecorder();
        var client = new HttpClient(new RecordingHandler(handler, recorder));
        var pageClient = new MicrosoftGraphPageClient(client, NullLogger<MicrosoftGraphPageClient>.Instance);
        var options = Options.Create(new MicrosoftConnectorOptions { UserId = "user@example.com" });
        return new MicrosoftImportWorker(repository, pageClient, options, NullLogger<MicrosoftImportWorker>.Instance);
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

    private static string CreateCalendarPage(string eventId, DateTime startUtc, DateTime lastModifiedUtc)
    {
        var payload = new
        {
            value = new[]
            {
                new
                {
                    id = eventId,
                    changeKey = "ck",
                    subject = $"Subject {eventId}",
                    start = new { dateTime = startUtc.ToString("O"), timeZone = "UTC" },
                    end = new { dateTime = startUtc.AddHours(1).ToString("O"), timeZone = "UTC" },
                    createdDateTime = startUtc.AddDays(-365).ToString("O"),
                    lastModifiedDateTime = lastModifiedUtc.ToString("O"),
                },
            },
        };

        return JsonSerializer.Serialize(payload);
    }

    private static HttpMessageHandler CreateEmptyCalendarPages(int pageCount) =>
        ClientFixture.CreateSequenceHandler(Enumerable.Repeat((HttpStatusCode.OK, """{"value":[]}"""), pageCount).ToArray());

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
