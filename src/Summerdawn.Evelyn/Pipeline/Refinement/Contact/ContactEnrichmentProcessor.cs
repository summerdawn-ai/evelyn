using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Calls the contact-enrichment agent and parses the structured result.
/// </summary>
internal sealed class ContactEnrichmentProcessor(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactEnrichmentProcessor> logger)
    : IContactEnrichmentProcessor, IDisposable
{
    private Lazy<Task<AIAgent>>? agentLazy;
    private bool disposed;

    /// <summary>
    /// Builds and enriches one contact from its derived source context.
    /// </summary>
    public async Task<ContactEnrichmentResult> EnrichAsync(ContactEnrichmentContext context, CancellationToken cancellationToken = default)
    {
        string enrichmentPrompt = promptBuilder.BuildEnrichmentPrompt(context);
        return await RunAsync(enrichmentPrompt, cancellationToken);
    }

    /// <summary>
    /// Runs the contact enrichment agent against a pre-built prompt.
    /// </summary>
    public async Task<ContactEnrichmentResult> RunAsync(string enrichmentPrompt, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Use this work item's token for construction so it can stop waiting for shared MCP discovery.
        var lazy = LazyInitializer.EnsureInitialized(ref agentLazy,
            () => new Lazy<Task<AIAgent>>(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services, cancellationToken)));
        var agent = await lazy.Value.WaitAsync(cancellationToken);
        var response = await agent.RunAsync(enrichmentPrompt, cancellationToken: cancellationToken);
        var result = ContactResponseParser.TryParseEnrichmentResponse(response.Text ?? string.Empty);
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
        if (agentLazy is { IsValueCreated: true } && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }
}
