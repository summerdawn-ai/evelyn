using System.Net;
using System.Text.Json;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.Pipeline.Import;

namespace Summerdawn.Evelyn.Tests;

internal static class ImportWorkerFixture
{
    public static MicrosoftImportWorker CreateMicrosoftWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler, out RequestRecorder recorder)
    {
        recorder = new RequestRecorder();
        var client = new HttpClient(new RecordingHandler(handler, recorder));
        var pageClient = new MicrosoftGraphPageClient(client, NullLogger<MicrosoftGraphPageClient>.Instance);
        var options = Options.Create(new MicrosoftConnectorOptions { UserId = "user@example.com" });
        return new MicrosoftImportWorker(repository, pageClient, options, NullLogger<MicrosoftImportWorker>.Instance);
    }

    public static LinkedInImportWorker CreateLinkedInWorker(SqliteEvelynRawRepositoryForImport repository, HttpMessageHandler handler) =>
        new(repository, new LinkedInDmaPageClient(new HttpClient(handler)),
            Options.Create(new LinkedInConnectorOptions { UserId = "linkedin-user" }), NullLogger<LinkedInImportWorker>.Instance);

    public static string CreateMicrosoftContactsPage(string contactId, string? nextLink = null)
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

    public static string CreateCalendarPage(string eventId, DateTime startUtc, DateTime lastModifiedUtc)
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

    public static HttpMessageHandler CreateEmptyCalendarPages(int pageCount) =>
        ClientFixture.CreateSequenceHandler(Enumerable.Repeat((HttpStatusCode.OK, """{"value":[]}"""), pageCount).ToArray());

    public static string CreateLinkedInConnectionsPage(string profileUrl, string? nextHref = null) =>
        CreateLinkedInConnectionsPageWithRows(nextHref, (profileUrl, "20 May 2026"));

    public static string CreateLinkedInConnectionsPageWithRows(string? nextHref, params (string ProfileUrl, string ConnectedOn)[] connections)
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

    public static string CreateLinkedInInboxPageWithDates(int start, int? nextStart, params string[] dates)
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
                            ["RECIPIENT PROFILE URL"] = "https://www.linkedin.com/in/bob",
                        }).ToArray(),
                },
            },
            ["paging"] = new Dictionary<string, object?>
            {
                ["count"] = dates.Length,
                ["start"] = start,
                ["total"] = start + dates.Length,
                ["links"] = nextStart.HasValue
                    ? new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["rel"] = "next",
                            ["href"] = $"https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=INBOX&start={nextStart.Value}",
                        },
                    }
                    : Array.Empty<object>(),
            },
        };

        return JsonSerializer.Serialize(payload);
    }

    public sealed class RequestRecorder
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
