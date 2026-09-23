using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Health;

/// <summary>
/// Provides live health checks for Apify clients.
/// </summary>
public static class ApifyLinkedInProfileClientHealthExtensions
{
    /// <summary>
    /// Checks whether the configured Apify client is healthy.
    /// </summary>
    /// <returns>A task that completes successfully when the client is healthy, or faults when the health check fails.</returns>
    public static async Task CheckHealthAsync(this ApifyLinkedInProfileClient client, CancellationToken cancellationToken = default)
    {
        // Query the authenticated account endpoint because it validates the API key without starting a profile actor run.
        using var request = new HttpRequestMessage(HttpMethod.Get, "../../users/me");
        using var response = await client.HttpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
