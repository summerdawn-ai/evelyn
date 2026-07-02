using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Tests.Import;
public sealed class LinkedInDirectImportWorkerTests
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

        var runId = await worker.RunAsync(LinkedInDownloadResource.Connections, DirectImportMode.Full);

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

        var runId = await worker.RunAsync(LinkedInDownloadResource.Connections, DirectImportMode.Full);

        // The checkpoint should still describe the last completed page when the run faults.
        var run = await fixture.LoadRunAsync(runId);
        var details = JsonSerializer.Deserialize<LinkedInDirectImportDetails>(run.DetailsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(details);
        Assert.Equal(1, details.LastCompletedPageNumber);
        Assert.Equal(1, details.NextStart);
    }

    private static LinkedInDirectImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var pageClient = new LinkedInDmaPageClient(client);
        return new LinkedInDirectImportWorker(repository, pageClient, Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }), NullLogger<LinkedInDirectImportWorker>.Instance);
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
}