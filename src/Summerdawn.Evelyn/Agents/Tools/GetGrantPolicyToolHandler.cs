using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines the tool that lets the federated query agent report the approved policy of the current caller.
/// </summary>
/// <remarks>
/// The policy is the friendly explanation of the federation grant. Exposing it through a tool keeps one federated query agent
/// instance usable for every caller, because no caller-specific text is baked into the system prompt.
/// </remarks>
internal static class GetGrantPolicyToolHandler
{
    private static readonly JsonSerializerOptions PolicySerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Creates the federation-grant policy function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var federationGrantProvider = services.GetRequiredService<IFederationGrantProvider>();

        async Task<string> GetGrantPolicy(CancellationToken cancellationToken)
        {
            var federationGrant = await federationGrantProvider.GetCurrentGrantAsync(cancellationToken)
                ?? throw new InvalidOperationException("This request has no approved federation grant, so there is no policy to report.");

            return JsonSerializer.Serialize(
                new { grant = federationGrant.Name, policy = federationGrant.PolicyText },
                PolicySerializerOptions);
        }

        const string getGrantPolicyDescription =
            "Get the approved policy for the current federation grant, including the friendly grant name and human-readable policy text. "
            + "Use it to answer questions about what the caller may access.";

        return AIFunctionFactory.Create(GetGrantPolicy, name: "get_grant_policy", description: getGrantPolicyDescription);
    }
}
