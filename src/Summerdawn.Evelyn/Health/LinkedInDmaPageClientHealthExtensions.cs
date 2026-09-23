using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Health;

/// <summary>
/// Provides live health checks for LinkedIn DMA clients.
/// </summary>
public static class LinkedInDmaPageClientHealthExtensions
{
    /// <summary>
    /// Checks whether the configured LinkedIn DMA client is healthy.
    /// </summary>
    /// <returns>A task that completes successfully when the client is healthy, or faults when the health check fails.</returns>
    public static async Task CheckHealthAsync(this LinkedInDmaPageClient client, CancellationToken cancellationToken = default)
    {
        // Fetch one connections page because successful enumeration proves the configured access token can access LinkedIn DMA.
        await using var pages = client.GetPagesAsync(LinkedInImportResource.Connections, cancellationToken: cancellationToken).GetAsyncEnumerator(cancellationToken);
        if (!await pages.MoveNextAsync())
        {
            throw new InvalidOperationException("LinkedIn did not return a health-check page.");
        }
    }
}
