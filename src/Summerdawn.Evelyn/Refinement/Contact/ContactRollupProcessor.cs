using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Calls the contact-rollup agent and parses the structured patch result.
/// </summary>
public sealed class ContactRollupProcessor(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactRollupProcessor> logger)
    : IContactRollupProcessor, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactRollup, services));
    private bool disposed;

    /// <inheritdoc />
    public async Task<ContactRollupPatch> RollupAsync(ContactRollupContext context, CancellationToken cancellationToken = default)
    {
        string rollupPrompt = promptBuilder.BuildRollupPrompt(context);
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(rollupPrompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var result = ContactResponseParser.TryParseRollupPatch(response);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact rollup payload for contact {ContactId}.", context.Contact.Id);
            throw new InvalidOperationException($"Contact rollup returned an invalid payload for contact '{context.Contact.Id}'.");
        }

        return result;
    }

    /// <summary>
    /// Disposes any created agent instance.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }
}

