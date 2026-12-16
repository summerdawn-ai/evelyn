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
    public async Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        await innerHandler.SendMessageAsync(await EnsureFoundryConversationAsync(request, cancellationToken), context, cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<StreamResponse> SendStreamingMessageAsync(SendMessageRequest request, A2ARequestContext? context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var normalizedRequest = await EnsureFoundryConversationAsync(request, cancellationToken);
        await foreach (var response in innerHandler.SendStreamingMessageAsync(normalizedRequest, context, cancellationToken))
        {
            yield return response;
        }
    }

    /// <inheritdoc/>
    public Task<AgentTask> GetTaskAsync(GetTaskRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.GetTaskAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<ListTasksResponse> ListTasksAsync(ListTasksRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.ListTasksAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<AgentTask> CancelTaskAsync(CancelTaskRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.CancelTaskAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public IAsyncEnumerable<StreamResponse> SubscribeToTaskAsync(SubscribeToTaskRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.SubscribeToTaskAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> CreateTaskPushNotificationConfigAsync(TaskPushNotificationConfig request,
        A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.CreateTaskPushNotificationConfigAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> GetTaskPushNotificationConfigAsync(GetTaskPushNotificationConfigRequest request,
        A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.GetTaskPushNotificationConfigAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<ListTaskPushNotificationConfigsResponse> ListTaskPushNotificationConfigsAsync(ListTaskPushNotificationConfigsRequest request,
        A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.ListTaskPushNotificationConfigsAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task DeleteTaskPushNotificationConfigAsync(DeleteTaskPushNotificationConfigRequest request,
        A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.DeleteTaskPushNotificationConfigAsync(request, context, cancellationToken);

    /// <inheritdoc/>
    public Task<AgentCard> GetExtendedAgentCardAsync(GetExtendedAgentCardRequest request, A2ARequestContext? context, CancellationToken cancellationToken) =>
        innerHandler.GetExtendedAgentCardAsync(request, context, cancellationToken);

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
