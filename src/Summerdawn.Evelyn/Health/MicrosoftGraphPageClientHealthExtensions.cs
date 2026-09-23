using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Health;

/// <summary>
/// Provides live health checks for Microsoft Graph clients.
/// </summary>
public static class MicrosoftGraphPageClientHealthExtensions
{
    /// <summary>
    /// Checks whether the configured Microsoft Graph client is healthy.
    /// </summary>
    /// <returns>A task that completes successfully when the client is healthy, or faults when the health check fails.</returns>
    public static async Task CheckHealthAsync(this MicrosoftGraphPageClient client, string userId, CancellationToken cancellationToken = default)
    {
        // Fetch one contacts page because successful enumeration proves the configured credentials can access Microsoft Graph.
        await using var pages = client.GetPagesAsync(MicrosoftImportResource.Contacts, userId, pageSize: 1, cancellationToken: cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        if (!await pages.MoveNextAsync())
        {
            throw new InvalidOperationException("Microsoft Graph did not return a health-check page.");
        }
    }
}
