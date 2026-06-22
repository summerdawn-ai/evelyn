using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Calls the contact-attribution agent and parses the structured result.
/// </summary>
public sealed class ContactAttributionProcessor(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactAttributionProcessor> logger)
    : IContactAttributionProcessor, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactAttribution, services));
    private bool disposed;

    /// <inheritdoc />
    public async Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default)
    {
        string prompt = promptBuilder.BuildAttributionPrompt(context);
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(prompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var result = ContactResponseParser.TryParseAttributionDecision(response);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact attribution payload for contact {ContactId}.", context.Contact.Id);
            throw new InvalidOperationException($"Contact attribution returned an invalid payload for contact '{context.Contact.Id}'.");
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
