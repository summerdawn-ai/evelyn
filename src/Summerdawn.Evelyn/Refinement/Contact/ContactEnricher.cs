using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Calls the contact-enrichment agent and parses the structured result.
/// </summary>
public sealed class ContactEnricher(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactEnricher> logger)
    : IContactEnricher, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services));
    private bool disposed;

    /// <summary>
    /// Builds and enriches one contact from its derived source context.
    /// </summary>
    public async Task<ContactEnricherResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default)
    {
        string enrichmentPrompt = promptBuilder.BuildEnrichmentPrompt(context);
        return await RunAsync(enrichmentPrompt, cancellationToken);
    }

    /// <summary>
    /// Runs the contact enrichment agent against a pre-built prompt.
    /// </summary>
    public async Task<ContactEnricherResult> RunAsync(string enrichmentPrompt, CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(enrichmentPrompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var result = ContactResponseParser.TryParseEnrichmentResult(response);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact enrichment payload.");
            throw new InvalidOperationException("Contact enrichment returned an invalid payload.");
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
