using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Calls the contact-attribution agent and parses the structured result.
/// </summary>
internal sealed class ContactAttributionProcessor(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactAttributionProcessor> logger)
    : IContactAttributionProcessor, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactAttribution, services));
    private bool disposed;

    /// <inheritdoc />
    public async Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default)
    {
        string prompt = promptBuilder.BuildAttributionPrompt(context);
        var agent = await agentLazy.Value;
        var response = await agent.RunAsync(prompt, cancellationToken: cancellationToken);
        var result = ContactResponseParser.TryParseAttributionResponse(response.Text ?? string.Empty);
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
