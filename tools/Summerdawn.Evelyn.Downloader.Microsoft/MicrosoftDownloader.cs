using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

using Azure.Core;

namespace Summerdawn.Evelyn.Downloader.Microsoft;

internal sealed class MicrosoftDownloader(HttpClient client)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public async Task DownloadAsync(Run run, CancellationToken cancellationToken = default)
    {
        string runJsonPath = Path.Combine(run.RunFolder, "run.json");
        await PersistRunAsync(run, runJsonPath, cancellationToken);

        string? requestUrl = run.NextLink;

        while (!string.IsNullOrWhiteSpace(requestUrl))
        {
            int nextPageNumber = run.LastCompletedPageNumber + 1;
            Console.WriteLine($"Downloading page {nextPageNumber}...");

            string responseJson = await SendRequestAsync(requestUrl, run.PageSize, cancellationToken);
            int itemCount = CountItems(responseJson);
            string? nextLink = ReadNextLink(responseJson);
            string pageTimestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
            string pageFilePath = Path.Combine(run.RunFolder, $"page-{nextPageNumber:D6}-{pageTimestamp}.json");

            await WriteTextAtomicallyAsync(pageFilePath, responseJson, cancellationToken);

            run.LastCompletedPageNumber = nextPageNumber;
            run.NextLink = nextLink;
            run.Status = nextLink is null ? "done" : "running";
            run.CompletedAtUtc = nextLink is null ? DateTimeOffset.UtcNow : null;

            await PersistRunAsync(run, runJsonPath, cancellationToken);

            Console.WriteLine($"Saved page {nextPageNumber} with {itemCount} item(s).");
            requestUrl = nextLink;
        }
    }

    private async Task<string> SendRequestAsync(string requestUrl, int pageSize, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        request.Headers.TryAddWithoutValidation("Prefer", "IdType=\"ImmutableId\"");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        string content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Microsoft Graph request failed with {(int)response.StatusCode} {response.ReasonPhrase}.{Environment.NewLine}{content}",
                null,
                response.StatusCode);
        }

        return content;
    }

    private static async Task PersistRunAsync(Run run, string runJsonPath, CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(run, JsonOptions);
        await WriteTextAtomicallyAsync(runJsonPath, json, cancellationToken);
    }

    private static async Task WriteTextAtomicallyAsync(string path, string content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temporaryPath = $"{path}.tmp";
        await File.WriteAllTextAsync(temporaryPath, content, Encoding.UTF8, cancellationToken);
        File.Move(temporaryPath, path, overwrite: true);
    }

    private static string? ReadNextLink(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("@odata.nextLink", out var nextLinkElement)
            ? nextLinkElement.GetString()
            : null;
    }

    private static int CountItems(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("value", out var valueElement) ||
            valueElement.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        return valueElement.GetArrayLength();
    }
}

internal sealed class GraphAuthenticationHandler(TokenCredential credential) : DelegatingHandler
{
    private const string GraphScope = "https://graph.microsoft.com/.default";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var accessToken = await credential.GetTokenAsync(new TokenRequestContext([GraphScope]), cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Token);
        return await base.SendAsync(request, cancellationToken);
    }
}
