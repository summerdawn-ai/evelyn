using Azure.AI.Extensions.OpenAI;
using Azure.AI.Projects;
using Azure.Core;

using Microsoft.Extensions.AI;

using OpenAI;

namespace Summerdawn.Evelyn.Agents;

// The OpenAI Responses bridge APIs remain marked experimental by the OpenAI package.
#pragma warning disable OPENAI001

/// <summary>
/// Holds the OpenAI client and provider-specific chat and conversation operations for one named provider.
/// </summary>
internal sealed record NamedAgentProvider(OpenAIClient OpenAIClient, Func<string, IChatClient> CreateChatClient,
    SemaphoreSlim? SessionGate, Func<CancellationToken, Task<string?>>? CreateConversation = null) : IDisposable
{
    /// <summary>
    /// Creates a provider that uses OpenAI-compatible chat-completions requests.
    /// </summary>
    /// <param name="client">The configured OpenAI-compatible client.</param>
    /// <param name="sessionGate">An optional shared concurrency gate for the provider.</param>
    /// <returns>A provider that creates chat-completions clients for configured models.</returns>
    public static NamedAgentProvider CreateChatCompletions(OpenAIClient client, SemaphoreSlim? sessionGate) =>
        new(client, model => CreateClient(client.GetChatClient(model).AsIChatClient(), sessionGate), sessionGate);

    /// <summary>
    /// Creates a provider that uses OpenAI-compatible Responses requests.
    /// </summary>
    /// <param name="client">The configured OpenAI-compatible client.</param>
    /// <param name="sessionGate">An optional shared concurrency gate for the provider.</param>
    /// <returns>A provider that creates Responses clients for configured models.</returns>
    public static NamedAgentProvider CreateResponses(OpenAIClient client, SemaphoreSlim? sessionGate) =>
        new(client, model => CreateClient(client.GetResponsesClient().AsIChatClient(model), sessionGate), sessionGate);

    /// <summary>
    /// Creates a provider for a Microsoft Foundry project using Azure identity and project-scoped Responses and Conversations clients.
    /// </summary>
    /// <param name="endpoint">The Microsoft Foundry project endpoint.</param>
    /// <param name="credential">The credential used to authenticate with Microsoft Foundry.</param>
    /// <param name="sessionGate">An optional shared concurrency gate for the provider.</param>
    /// <returns>A provider that can create chat clients and provider-hosted conversations.</returns>
    public static NamedAgentProvider CreateFoundryProject(string endpoint, TokenCredential credential, SemaphoreSlim? sessionGate)
    {
        var projectClient = new AIProjectClient(new Uri(endpoint, UriKind.Absolute), credential);
        var projectOpenAIClient = projectClient.ProjectOpenAIClient;
        OpenAIClient openAIClient = projectOpenAIClient;
        var conversationsClient = projectOpenAIClient.GetProjectConversationsClient();
        return new(
            openAIClient,
            // Foundry project endpoints require the project-scoped Responses client so the SDK
            // targets the project's model route rather than the account-level Responses route.
            model => CreateClient(projectOpenAIClient.GetProjectResponsesClientForModel(model).AsIChatClient(model), sessionGate),
            sessionGate,
            cancellationToken => CreateFoundryProjectConversationAsync(conversationsClient, cancellationToken));
    }

    /// <summary>
    /// Tries to create a provider-hosted conversation when the provider supports project conversations.
    /// </summary>
    /// <param name="cancellationToken">Cancels the conversation creation request.</param>
    /// <returns>A stable provider conversation ID, or <see langword="null"/> when unsupported.</returns>
    public Task<string?> TryCreateConversationIdAsync(CancellationToken cancellationToken) =>
        CreateConversation is null ? Task.FromResult<string?>(null) : CreateConversation(cancellationToken);

    /// <inheritdoc />
    public void Dispose() => SessionGate?.Dispose();

    /// <summary>
    /// Creates an empty Microsoft Foundry project conversation through the project-scoped SDK client.
    /// </summary>
    /// <param name="conversationsClient">The project-scoped conversations client.</param>
    /// <param name="cancellationToken">Cancels the conversation creation request.</param>
    /// <returns>The stable <c>conv_*</c> conversation identifier.</returns>
    private static async Task<string?> CreateFoundryProjectConversationAsync(ProjectConversationsClient conversationsClient, CancellationToken cancellationToken)
    {
        var conversation = await conversationsClient.CreateProjectConversationAsync(new ProjectConversationCreationOptions(), cancellationToken);
        return conversation.Value.Id;
    }

    private static IChatClient CreateClient(IChatClient client, SemaphoreSlim? sessionGate) =>
        sessionGate is null ? client : new ThrottledChatClient(client, sessionGate);
}
