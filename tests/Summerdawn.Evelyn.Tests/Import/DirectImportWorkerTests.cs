using System.Net;
using System.Text;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;
using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Tests.Import;

public sealed class DirectImportWorkerTests
{
    [Fact]
    public async Task MicrosoftDirectWorker_HappyPath_CompletesRunAndWritesData()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Null(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task MicrosoftDirectWorker_FaultPath_MarksRunFaultedAndStopsProcessing()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")),
            out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Faulted", run.State);
        Assert.NotNull(run.LastErrorResponseJson);
        Assert.Equal(1, await fixture.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task MicrosoftDirectWorker_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")),
            out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal("https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2", details.ContinuationToken);
    }

    [Fact]
    public async Task MicrosoftDirectWorker_ResumeMode_ContinuesStoredPayload()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var firstWorker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1", "https://graph.microsoft.com/v1.0/users/user@example.com/contacts?page=2")),
                (HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")),
            out _);

        var runId = await firstWorker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full);
        var firstRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(firstRun);
        Assert.Equal("Faulted", firstRun.State);

        var resumeWorker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-2"))),
            out _);

        var resumedRunId = await resumeWorker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Resume, resumeRunId: runId);

        Assert.Equal(runId, resumedRunId);
        var resumedRun = await fixture.LoadRunAsync(runId);
        Assert.NotNull(resumedRun);
        Assert.Equal("Completed", resumedRun.State);
        Assert.Equal(2, await fixture.CountAsync("MicrosoftContact"));
    }

    [Fact]
    public async Task MicrosoftDirectWorker_IncrementalMode_UsesProvidedTimestampCutoff()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var fromTimestampUtc = DateTime.ParseAsUtc("2026-06-01T10:00:00Z");
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Incremental, fromTimestampUtc: fromTimestampUtc);

        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"lastModifiedDateTime ge {fromTimestampUtc:O}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });
        Assert.NotNull(details);
        Assert.Equal($"lastModifiedDateTime ge {fromTimestampUtc:O}", details.Filter);
    }

    [Fact]
    public async Task MicrosoftDirectWorker_FullMode_UsesProvidedFilterAndSelect()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        const string filter = "displayName eq 'Alice'";
        const string select = "id,displayName";
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("contact-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Contacts, DirectImportMode.Full, filter: filter, select: select);

        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"$filter={filter}", requestedUri);
        Assert.Contains($"$select={select}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });

        Assert.NotNull(details);
        Assert.Equal(filter, details.Filter);
        Assert.Equal(select, details.Select);
    }

    [Fact]
    public async Task MicrosoftDirectWorker_FullCalendarMode_UsesProvidedStartAndEndRange()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var startDateTimeUtc = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");
        var endDateTimeUtc = DateTime.ParseAsUtc("2026-01-15T23:59:59Z");
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler((HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1"))),
            out var recorder);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Calendar, DirectImportMode.Full, startDateTimeUtc: startDateTimeUtc,
            endDateTimeUtc: endDateTimeUtc);

        Assert.Single(recorder.RequestUris);
        string requestedUri = Uri.UnescapeDataString(recorder.RequestUris[0]);
        Assert.Contains($"startDateTime={startDateTimeUtc:O}", requestedUri);
        Assert.Contains($"endDateTime={endDateTimeUtc:O}", requestedUri);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });

        Assert.NotNull(details);
        Assert.Equal(startDateTimeUtc.ToString("O"), details.StartDateTime);
        Assert.Equal(endDateTimeUtc.ToString("O"), details.EndDateTime);
    }

    [Fact]
    public async Task MicrosoftDirectWorker_CalendarCheckpoint_StoresCompositeContinuationTokenWithoutSliceFields()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateMicrosoftWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1", "https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2")),
                (HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"boom\"}}")),
            out _);

        var runId = await worker.RunAsync(MicrosoftDownloadResource.Calendar, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<MicrosoftDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });

        Assert.NotNull(details);
        Assert.StartsWith("https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?page=2|start=", details.ContinuationToken);
        Assert.Contains("&end=", details.ContinuationToken);
        Assert.Contains("&sliceStart=", details.ContinuationToken);
        Assert.Contains("&sliceEnd=", details.ContinuationToken);
    }

    [Fact]
    public async Task MicrosoftGraphPageClient_CalendarContinuationToken_AdvancesToNextSlice()
    {
        var recorder = new RequestRecorder();
        var client = new HttpClient(new RecordingHandler(
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("event-1")),
                (HttpStatusCode.OK, CreateMicrosoftContactsPage("event-2"))),
            recorder));
        var pageClient = new MicrosoftGraphPageClient(client, NullLogger<MicrosoftGraphPageClient>.Instance);

        var pages = new List<MicrosoftPageResult>();
        await foreach (var page in pageClient.GetPagesAsync(
                           MicrosoftDownloadResource.Calendar,
                           "user@example.com",
                           startDateTime: "2019-01-01T00:00:00.0000000Z",
                           endDateTime: "2026-01-01T00:00:00.0000000Z"))
        {
            pages.Add(page);
        }

        Assert.Equal(2, recorder.RequestUris.Count);
        Assert.Equal(2, pages.Count);
        Assert.Contains("|start=", pages[0].ContinuationToken);
        Assert.Null(pages[1].ContinuationToken);

        string firstStart = GetDecodedQueryValue(recorder.RequestUris[0], "startDateTime");
        string firstEnd = GetDecodedQueryValue(recorder.RequestUris[0], "endDateTime");
        string secondStart = GetDecodedQueryValue(recorder.RequestUris[1], "startDateTime");
        string secondEnd = GetDecodedQueryValue(recorder.RequestUris[1], "endDateTime");

        Assert.Equal(firstStart, secondEnd);
        Assert.NotEqual(firstStart, secondStart);
        Assert.Equal("2019-01-01T00:00:00.0000000Z", secondStart);
        Assert.Equal("2026-01-01T00:00:00.0000000Z", firstEnd);
    }

    [Fact]
    public async Task LinkedInDirectWorker_HappyPath_CompletesRunAndWritesData()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice")),
                (HttpStatusCode.NotFound, """{"message":"no data found"}""")));

        var runId = await worker.RunAsync(LinkedInDownloadResource.Connections, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        Assert.NotNull(run);
        Assert.Equal("Completed", run.State);
        Assert.Equal(1, await fixture.CountAsync("LinkedInConnection"));
    }

    [Fact]
    public async Task LinkedInDirectWorker_FaultPath_PreservesTheLastSuccessfulCheckpoint()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        var worker = CreateLinkedInWorker(
            fixture.ImportRepository,
            CreateSequenceHandler(
                (HttpStatusCode.OK, CreateLinkedInConnectionsPage("https://www.linkedin.com/in/alice", "https://www.linkedin.com/in/alice?page=1")),
                (HttpStatusCode.InternalServerError, "{\"message\":\"boom\"}")));

        var runId = await worker.RunAsync(LinkedInDownloadResource.Connections, DirectImportMode.Full);

        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<LinkedInDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal(1, details.NextStart);
    }

    [Fact]
    public async Task LegacyImportService_ContactsPathUsesUpsertWithoutClearingTable()
    {
        await using var fixture = await RawDatabaseFixture.CreateAsync();
        string exportRoot = Path.Combine(fixture.DirectoryPath, "export");
        string userFolder = "user@example.com";
        string runOne = "20260601T000000Z";
        string runTwo = "20260602T000000Z";
        string contactsResourceDir = Path.Combine(exportRoot, "Microsoft", userFolder, "contacts");
        Directory.CreateDirectory(Path.Combine(contactsResourceDir, runOne));
        Directory.CreateDirectory(Path.Combine(contactsResourceDir, runTwo));

        await File.WriteAllTextAsync(Path.Combine(contactsResourceDir, runOne, "page-000001.json"), CreateMicrosoftContactsPage("contact-a"));
        await File.WriteAllTextAsync(Path.Combine(contactsResourceDir, runTwo, "page-000001.json"), CreateMicrosoftContactsPage("contact-b"));

        var service = new ImportService(
            fixture.Repository,
            Options.Create(new MicrosoftConnectorOptions
            {
                UserId = userFolder,
                TenantId = "tenant",
            }),
            Options.Create(new LinkedInConnectorOptions
            {
                UserId = "linkedin-user",
            }));

        await Assert.ThrowsAsync<SqliteException>(() => service.ImportMicrosoftAsync(MicrosoftDownloadResource.Contacts, exportRoot, runOne));
        await Assert.ThrowsAsync<SqliteException>(() => service.ImportMicrosoftAsync(MicrosoftDownloadResource.Contacts, exportRoot, runTwo));

        Assert.Equal(2, await fixture.CountAsync("MicrosoftContact"));
        Assert.Equal(2, await fixture.CountAsync("ImportRun"));
    }

    private static MicrosoftDirectImportWorker CreateMicrosoftWorker(SqliteRawRepositoryForImport repository, HttpMessageHandler handler,
        out RequestRecorder recorder)
    {
        recorder = new RequestRecorder();
        var client = new HttpClient(new RecordingHandler(handler, recorder));
        var pageClient = new MicrosoftGraphPageClient(client, NullLogger<MicrosoftGraphPageClient>.Instance);
        var options = Options.Create(new MicrosoftConnectorOptions { TenantId = "tenant-id", UserId = "user@example.com" });
        return new MicrosoftDirectImportWorker(repository, pageClient, options, NullLogger<MicrosoftDirectImportWorker>.Instance);
    }

    private static LinkedInDirectImportWorker CreateLinkedInWorker(SqliteRawRepositoryForImport repository, HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var pageClient = new LinkedInDmaPageClient(client);
        return new LinkedInDirectImportWorker(repository, pageClient, Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }),
            NullLogger<LinkedInDirectImportWorker>.Instance);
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

    private static string GetDecodedQueryValue(string requestUri, string key)
    {
        var uri = new Uri(requestUri);
        foreach (string segment in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int separatorIndex = segment.IndexOf('=');
            if (separatorIndex < 0)
            {
                continue;
            }

            string currentKey = Uri.UnescapeDataString(segment[..separatorIndex]);
            if (!string.Equals(currentKey, key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return Uri.UnescapeDataString(segment[(separatorIndex + 1)..]);
        }

        throw new InvalidOperationException($"Missing query string value '{key}' in '{requestUri}'.");
    }

    private static HttpMessageHandler CreateSequenceHandler(params (HttpStatusCode StatusCode, string Content)[] responses) =>
        new SequenceHandler(responses);

    private sealed class SequenceHandler((HttpStatusCode StatusCode, string Content)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode StatusCode, string Content)> queue = new(responses);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (queue.Count == 0)
            {
                throw new InvalidOperationException("No queued response is available.");
            }

            var next = queue.Dequeue();
            return Task.FromResult(new HttpResponseMessage(next.StatusCode)
            {
                Content = new StringContent(next.Content, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class RecordingHandler(HttpMessageHandler innerHandler, RequestRecorder recorder) : DelegatingHandler(innerHandler)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            recorder.RequestUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class RequestRecorder
    {
        public List<string> RequestUris { get; } = [];
    }

    private sealed class RawDatabaseFixture : IAsyncDisposable
    {
        private RawDatabaseFixture(string directoryPath, SqliteEvelynRawRepository repository, SqliteRawRepositoryForImport importRepository)
        {
            DirectoryPath = directoryPath;
            Repository = repository;
            ImportRepository = importRepository;
        }

        public string DirectoryPath { get; }

        public SqliteEvelynRawRepository Repository { get; }

        public SqliteRawRepositoryForImport ImportRepository { get; }

        public static async Task<RawDatabaseFixture> CreateAsync()
        {
            string directory = Path.Combine(Path.GetTempPath(), $"evelyn-raw-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);

            var repo = new SqliteEvelynRawRepository(Path.Combine(directory, "raw.db"));
            await repo.CreateAsync();
            await repo.MigrateAsync();
            var importRepo = new SqliteRawRepositoryForImport(Path.Combine(directory, "raw.db"));
            return new RawDatabaseFixture(directory, repo, importRepo);
        }

        public async Task<RunRecord> LoadRunAsync(Guid runId)
        {
            await using var connection = Repository.OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT Id, Type, State, DetailsJson, LastErrorResponseJson, CreatedAtUtc, UpdatedAtUtc
                FROM Run
                WHERE Id = $id
                """;
            command.Parameters.AddWithValue("$id", runId.ToString("D"));
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());

            return new RunRecord(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                DateTime.ParseAsUtc(reader.GetString(5)),
                DateTime.ParseAsUtc(reader.GetString(6)));
        }

        public async Task<int> CountAsync(string tableName)
        {
            await using var connection = Repository.OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM {tableName}";
            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
