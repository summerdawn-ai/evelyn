using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines safe federation-administration tools for the assistant agent.
/// </summary>
internal static class FederationToolHandler
{
    /// <summary>
    /// Creates the function that lists safe federation peer summaries.
    /// </summary>
    internal static AIFunction CreateListPeers(IServiceProvider services)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        async Task<string> ListFederationPeers(CancellationToken cancellationToken)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var federationService = scope.ServiceProvider.GetRequiredService<FederationService>();
            var peers = await federationService.ListPeersAsync(cancellationToken);
            return SerializePeers("listed", peers);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/list-federation-peers-description.md");
        return AIFunctionFactory.Create(ListFederationPeers, name: "list_federation_peers", description: description);
    }

    /// <summary>
    /// Creates the function that lists safe federation grant summaries.
    /// </summary>
    internal static AIFunction CreateListGrants(IServiceProvider services)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        async Task<string> ListFederationGrants(CancellationToken cancellationToken)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var federationService = scope.ServiceProvider.GetRequiredService<FederationService>();
            var grants = await federationService.ListGrantsAsync(cancellationToken);
            return Serialize("listed", grants);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/list-federation-grants-description.md");
        return AIFunctionFactory.Create(ListFederationGrants, name: "list_federation_grants", description: description);
    }

    /// <summary>
    /// Creates the function that adds a federation grant.
    /// </summary>
    internal static AIFunction CreateAddGrant(IServiceProvider services)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        async Task<string> CreateFederationGrant(string name, string policyText, CancellationToken cancellationToken)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var federationService = scope.ServiceProvider.GetRequiredService<FederationService>();
            var grant = await federationService.CreateGrantAsync(new CreateFederationGrantRequest(name, policyText), cancellationToken);
            return Serialize("created", [grant]);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/create-federation-grant-description.md");
        return AIFunctionFactory.Create(CreateFederationGrant, name: "create_federation_grant", description: description);
    }

    /// <summary>
    /// Creates the function that updates a federation grant.
    /// </summary>
    internal static AIFunction CreateUpdateGrant(IServiceProvider services)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        async Task<string> UpdateFederationGrant(string id, string name, string policyText, CancellationToken cancellationToken)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var federationService = scope.ServiceProvider.GetRequiredService<FederationService>();
            var grant = await federationService.UpdateGrantAsync(id, new UpdateFederationGrantRequest(name, policyText), cancellationToken)
                ?? throw new ArgumentException($"No federation grant with id '{id}' exists.", nameof(id));
            return Serialize("updated", [grant]);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/update-federation-grant-description.md");
        return AIFunctionFactory.Create(UpdateFederationGrant, name: "update_federation_grant", description: description);
    }

    /// <summary>
    /// Creates the function that deletes a federation grant.
    /// </summary>
    internal static AIFunction CreateDeleteGrant(IServiceProvider services)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();

        async Task<string> DeleteFederationGrant(string id, CancellationToken cancellationToken)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var federationService = scope.ServiceProvider.GetRequiredService<FederationService>();
            var grant = await federationService.GetGrantAsync(id, cancellationToken)
                ?? throw new ArgumentException($"No federation grant with id '{id}' exists.", nameof(id));
            await federationService.DeleteGrantAsync(id, cancellationToken);
            return Serialize("deleted", [grant]);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/delete-federation-grant-description.md");
        return AIFunctionFactory.Create(DeleteFederationGrant, name: "delete_federation_grant", description: description);
    }

    private static string Serialize(string operation, IReadOnlyList<FederationGrantResponse> grants) =>
        JsonSerializer.Serialize(new FederationGrantToolResult(operation, grants.Select(ToToolResponse).ToArray()), JsonSerializerOptions.Web);

    private static string SerializePeers(string operation, IReadOnlyList<FederationPeerResponse> peers) =>
        JsonSerializer.Serialize(
            new FederationPeerToolResult(
                operation,
                peers.Select(peer => new FederationPeerToolSummary(peer.Name, peer.PolicyText)).ToArray()),
            JsonSerializerOptions.Web);

    private static FederationGrantToolResponse ToToolResponse(FederationGrantResponse grant) =>
        new(grant.Id, grant.Name, grant.PolicyText, grant.CreatedUtc, grant.LastUpdatedUtc);

    private sealed record FederationGrantToolResult(string Operation, IReadOnlyList<FederationGrantToolResponse> Grants);

    private sealed record FederationPeerToolResult(string Operation, IReadOnlyList<FederationPeerToolSummary> Peers);

    private sealed record FederationGrantToolResponse(string Id, string Name, string PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);

    private sealed record FederationPeerToolSummary(string Name, string? PolicyText);
}
