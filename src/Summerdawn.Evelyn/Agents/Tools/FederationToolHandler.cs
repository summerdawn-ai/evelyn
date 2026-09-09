using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines safe federation-administration tools for the personal query agent.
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

        return AIFunctionFactory.Create(ListFederationPeers, name: "list_federation_peers",
            description: "List configured sharing peers with their names, endpoints, and current policies. Never include peer API keys, IDs, or other tool payload.");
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

        return AIFunctionFactory.Create(ListFederationGrants, name: "list_federation_grants",
            description: "List share grants in a complete Markdown table with exactly the 'Name' and 'Policy' columns. Put only the full, unquoted policy text in the 'Policy' column. Do not repeat grant IDs, API keys, or other tool payload.");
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
            return Serialize("created", [ToSummary(grant)]);
        }

        return AIFunctionFactory.Create(CreateFederationGrant, name: "create_federation_grant",
            description: "Create a share grant from a caller name and a policy in the exact form 'Access to <scope>.' Preserve the requested resource and all meaningful restrictions; rephrase 'Give Nathan access to my business contacts' as 'Access to business contacts.' After the tool completes, show the complete grant in a Markdown table with exactly the 'Name' and 'Policy' columns, putting only the full, unquoted policy text in the 'Policy' column. Do not repeat the grant ID, API key, or other tool payload.");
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
            return Serialize("updated", [ToSummary(grant)]);
        }

        return AIFunctionFactory.Create(UpdateFederationGrant, name: "update_federation_grant",
            description: "Update a share grant's caller name and policy by id. The policy must use the exact form 'Access to <scope>.' and preserve the requested resource and all meaningful restrictions. After the tool completes, show the complete grant in a Markdown table with exactly the 'Name' and 'Policy' columns, putting only the full, unquoted policy text in the 'Policy' column. Do not repeat the grant ID, API key, or other tool payload.");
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
            return Serialize("deleted", [ToSummary(grant)]);
        }

        return AIFunctionFactory.Create(DeleteFederationGrant, name: "delete_federation_grant",
            description: "Delete a share grant by id. After the tool completes, confirm only that the grant was deleted and do not repeat the grant ID, API key, or other tool payload.");
    }

    private static string Serialize(string operation, IReadOnlyList<FederationGrantSummary> grants) =>
        JsonSerializer.Serialize(new FederationGrantToolResult(operation, grants), JsonSerializerOptions.Web);

    private static string SerializePeers(string operation, IReadOnlyList<FederationPeerSummary> peers) =>
        JsonSerializer.Serialize(new FederationPeerToolResult(operation, peers), JsonSerializerOptions.Web);

    private static FederationGrantSummary ToSummary(FederationGrantDetails grant) =>
        new(grant.Id, grant.Name, grant.PolicyText, grant.CreatedUtc, grant.LastUpdatedUtc);

    private sealed record FederationGrantToolResult(string Operation, IReadOnlyList<FederationGrantSummary> Grants);

    private sealed record FederationPeerToolResult(string Operation, IReadOnlyList<FederationPeerSummary> Peers);
}
