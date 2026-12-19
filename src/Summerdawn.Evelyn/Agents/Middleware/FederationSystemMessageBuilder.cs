using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Agents.Middleware;

/// <summary>
/// Builds current federation context messages for peer agent invocations.
/// </summary>
/// <remarks>
/// Only peer names and policy descriptions are exposed to the assistant agent. Endpoints and
/// API keys remain in the application database and are resolved by <see cref="AskAnotherAgentToolHandler"/>.
/// </remarks>
internal static class FederationSystemMessageBuilder
{
    /// <summary>
    /// Builds a system message that lists the currently configured external federation peers.
    /// </summary>
    internal static async Task<ChatMessage> BuildPeersMessageAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynAppDbContext>>();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var peers = await dbContext.FederationPeers
            .AsNoTracking()
            .OrderBy(peer => peer.Name)
            .Select(peer => new FederationPeerPromptEntry(peer.Name, peer.PolicyText))
            .ToListAsync(cancellationToken);

        return new ChatMessage(ChatRole.System, BuildPeersText(peers));
    }

    /// <summary>
    /// Builds a system message that identifies the authenticated caller's current approved grant.
    /// </summary>
    internal static async Task<ChatMessage> BuildGrantMessageAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var federationGrantProvider = services.GetRequiredService<IFederationGrantProvider>();
        var federationGrant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken)
            ?? throw new InvalidOperationException("This request has no approved federation grant, so there is no policy to add to the agent context.");

        return new ChatMessage(ChatRole.System, $"""
            ## Caller’s Approved Federation Grant

            Grant name: {federationGrant.Name}
            Policy: {federationGrant.PolicyText}
            """);
    }

    /// <summary>
    /// Formats the configured federation peers as a system message.
    /// </summary>
    internal static string BuildPeersText(IReadOnlyList<FederationPeerPromptEntry> peers)
    {
        const string heading = "## External Sharing Peers";
        if (peers.Count == 0)
        {
            return $"""
                {heading}

                No external sharing peers are currently configured. Do not call ask_another_agent.
                """;
        }

        var lines = peers.Select(peer => string.IsNullOrWhiteSpace(peer.PolicyText)
            ? $"- Peer name: {peer.Name}"
            : $"- Peer name: {peer.Name}{Environment.NewLine}  Policy: {peer.PolicyText.ReplaceLineEndings(Environment.NewLine + "  ")}");

        return $"""
            {heading}

            For ask_another_agent, use a peer name exactly as listed and do not invent peer names.

            {string.Join(Environment.NewLine, lines)}
            """;
    }

    internal sealed record FederationPeerPromptEntry(string Name, string? PolicyText);
}
