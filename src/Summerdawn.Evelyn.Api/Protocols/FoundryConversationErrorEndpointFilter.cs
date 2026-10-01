using System.ClientModel;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Turns Foundry's <c>conversation_not_found</c> client error into an HTTP 400 response.
/// </summary>
internal sealed class FoundryConversationErrorEndpointFilter : IEndpointFilter
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            if (await next(context) is IResult result)
            {
                await result.ExecuteAsync(context.HttpContext);
            }
        }
        catch (ClientResultException exception) when (
            !context.HttpContext.Response.HasStarted
            && exception.Message.Contains("conversation_not_found", StringComparison.Ordinal))
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.HttpContext.Response.WriteAsJsonAsync(new { code = "conversation_not_found" });
        }

        return Results.Empty;
    }
}
