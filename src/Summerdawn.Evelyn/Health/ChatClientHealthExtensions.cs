using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Health;

/// <summary>
/// Provides live health checks for chat clients.
/// </summary>
public static class ChatClientHealthExtensions
{
    /// <summary>
    /// Checks whether the configured chat client is healthy.
    /// </summary>
    /// <returns>A task that completes successfully when the client is healthy, or faults when the health check fails.</returns>
    public static async Task CheckHealthAsync(this IChatClient client, CancellationToken cancellationToken = default)
    {
        // Request a minimal completion because a successful response proves the provider accepts requests for the configured model.
        await client.GetResponseAsync("Respond with OK.", cancellationToken: cancellationToken);
    }
}
