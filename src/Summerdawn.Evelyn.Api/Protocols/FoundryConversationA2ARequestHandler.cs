using System.Runtime.CompilerServices;

using A2A;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Creates Foundry conversations for new A2A message chains before the native A2A server resolves an agent session.
/// </summary>
/// <remarks>
/// The returned <c>conv_*</c> ID becomes the A2A context ID, so clients can resume the provider-owned
/// conversation without Evelyn storing an A2A-to-Foundry identifier mapping.
/// </remarks>
internal sealed class FoundryConversationA2ARequestHandler(IA2ARequestHandler innerHandler, ChatClientFactory chatClientFactory) : IA2ARequestHandler
{
    /// <inheritdoc/>
    public async Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, CancellationToken cancellationToken) =>
        await innerHandler.SendMessageAsync(await EnsureFoundryConversationAsync(request, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<StreamResponse> SendStreamingMessageAsync(SendMessageRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var normalizedRequest = await EnsureFoundryConversationAsync(request, cancellationToken);
        await foreach (var response in innerHandler.SendStreamingMessageAsync(normalizedRequest, cancellationToken))
        {
            yield return response;
        }
    }

    /// <inheritdoc/>
    public Task<AgentTask> GetTaskAsync(GetTaskRequest request, CancellationToken cancellationToken) => innerHandler.GetTaskAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<ListTasksResponse> ListTasksAsync(ListTasksRequest request, CancellationToken cancellationToken) => innerHandler.ListTasksAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<AgentTask> CancelTaskAsync(CancelTaskRequest request, CancellationToken cancellationToken) => innerHandler.CancelTaskAsync(request, cancellationToken);

    /// <inheritdoc/>
    public IAsyncEnumerable<StreamResponse> SubscribeToTaskAsync(SubscribeToTaskRequest request, CancellationToken cancellationToken) =>
        innerHandler.SubscribeToTaskAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> CreateTaskPushNotificationConfigAsync(CreateTaskPushNotificationConfigRequest request, CancellationToken cancellationToken) =>
        innerHandler.CreateTaskPushNotificationConfigAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> GetTaskPushNotificationConfigAsync(GetTaskPushNotificationConfigRequest request, CancellationToken cancellationToken) =>
        innerHandler.GetTaskPushNotificationConfigAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<ListTaskPushNotificationConfigResponse> ListTaskPushNotificationConfigAsync(ListTaskPushNotificationConfigRequest request,
        CancellationToken cancellationToken) => innerHandler.ListTaskPushNotificationConfigAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task DeleteTaskPushNotificationConfigAsync(DeleteTaskPushNotificationConfigRequest request, CancellationToken cancellationToken) =>
        innerHandler.DeleteTaskPushNotificationConfigAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<AgentCard> GetExtendedAgentCardAsync(GetExtendedAgentCardRequest request, CancellationToken cancellationToken) =>
        innerHandler.GetExtendedAgentCardAsync(request, cancellationToken);

    private async Task<SendMessageRequest> EnsureFoundryConversationAsync(SendMessageRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Message.ContextId))
        {
            return request;
        }

        string? conversationId = await chatClientFactory.TryCreateConversationIdAsync(AgentType.Interactive, cancellationToken);
        if (string.IsNullOrWhiteSpace(conversationId))
        {
            throw new BadHttpRequestException("A2A requires a Foundry Project provider that supports conversations.");
        }

        request.Message.ContextId = conversationId;
        return request;
    }
}
