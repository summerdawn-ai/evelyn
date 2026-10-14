using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Calls the contact-deduplication agent and parses the structured result.
/// </summary>
internal sealed class ContactDeduplicationProcessor(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactDeduplicationProcessor> logger)
    : IContactDeduplicationProcessor, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactDeduplication, services));
    private bool disposed;

    /// <inheritdoc />
    public async Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default)
    {
        string prompt = promptBuilder.BuildDeduplicationPrompt(context);
        var agent = await agentLazy.Value;
        var response = await agent.RunAsync(prompt, cancellationToken: cancellationToken);
        var result = ContactResponseParser.TryParseDeduplicationResponse(response.Text ?? string.Empty);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact deduplication payload for identity {IdentityId}.", context.CandidateIdentity.Id);
            throw new InvalidOperationException($"Contact deduplication returned an invalid payload for identity '{context.CandidateIdentity.Id}'.");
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
