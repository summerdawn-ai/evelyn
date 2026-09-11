using AGUI.Abstractions;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Creates a provider conversation for AG-UI requests that do not specify a thread identifier.
/// </summary>
internal sealed class FoundryConversationThreadIdEndpointFilter(ChatClientFactory chatClientFactory) : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var input = context.Arguments.OfType<RunAgentInput>().FirstOrDefault();
        if (input is null)
        {
            return await next(context);
        }

        if (string.IsNullOrWhiteSpace(input.ThreadId))
        {
            string? conversationId = await chatClientFactory.TryCreateConversationIdAsync(AgentType.Interactive, context.HttpContext.RequestAborted);
            if (!string.IsNullOrWhiteSpace(conversationId))
            {
                input.ThreadId = conversationId;
            }
        }

        return await next(context);
    }
}
