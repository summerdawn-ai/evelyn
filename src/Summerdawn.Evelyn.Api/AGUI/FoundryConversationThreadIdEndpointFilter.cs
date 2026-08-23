using AGUI.Abstractions;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Replaces non-provider AG-UI thread identifiers with provider conversation identifiers when Query supports them.
/// </summary>
internal sealed class FoundryConversationThreadIdEndpointFilter(ChatClientFactory chatClientFactory) : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var input = context.Arguments.OfType<RunAgentInput>().SingleOrDefault();
        if (input?.ThreadId?.StartsWith("conv_", StringComparison.Ordinal) is not true)
        {
            string? conversationId = await chatClientFactory.TryCreateConversationIdAsync(AgentKeys.Query, context.HttpContext.RequestAborted);
            if (!string.IsNullOrWhiteSpace(conversationId) && input is not null)
            {
                input.ThreadId = conversationId;
            }
        }

        return await next(context);
    }
}
