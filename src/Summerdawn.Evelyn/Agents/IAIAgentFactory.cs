using Microsoft.Agents.AI;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Creates configured <see cref="AIAgent"/> instances by key.
/// Tool dependencies are resolved from the caller's scoped <see cref="IServiceProvider"/>.
/// </summary>
public interface IAIAgentFactory
{
    /// <summary>
    /// Creates an <see cref="AIAgent"/> for the specified agent key.
    /// </summary>
    /// <param name="key">
    /// The agent key as defined in <c>agents.json</c>.
    /// </param>
    /// <param name="scopedServices">
    /// The caller's scoped service provider. Tool implementations resolve their dependencies
    /// (e.g. <c>IEvelynRawRepository</c>) from this scope.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public Task<AIAgent> CreateAsync(
        string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default);
}
