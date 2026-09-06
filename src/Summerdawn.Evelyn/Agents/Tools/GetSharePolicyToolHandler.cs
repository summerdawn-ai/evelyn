using System.Text.Json;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines the tool that lets the shared agent report the approved policy of the current caller.
/// </summary>
/// <remarks>
/// The policy is the friendly explanation of the share. Exposing it through a tool keeps one shared agent
/// instance usable for every caller, because no caller-specific text is baked into the system prompt.
/// </remarks>
internal static class GetSharePolicyToolHandler
{
    private static readonly JsonSerializerOptions PolicySerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Creates the share-policy function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var profileProvider = services.GetRequiredService<IShareProfileProvider>();

        async Task<string> GetSharePolicy(CancellationToken cancellationToken)
        {
            var profile = await profileProvider.GetCurrentProfileAsync(cancellationToken)
                ?? throw new InvalidOperationException("This request has no approved share, so there is no policy to report.");

            return JsonSerializer.Serialize(
                new { share = profile.Name, policy = profile.PolicyText, allowedTables = profile.AllowedTables },
                PolicySerializerOptions);
        }

        const string getSharePolicyDescription =
            "Get the approved sharing policy for the current caller, including the friendly share name, the human-readable policy text, "
            + "and the list of tables the caller may read. Use it to answer questions about what is shared and to explain refusals.";

        return AIFunctionFactory.Create(GetSharePolicy, name: "get_share_policy", description: getSharePolicyDescription);
    }
}
