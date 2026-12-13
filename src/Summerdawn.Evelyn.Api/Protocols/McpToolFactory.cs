using System.ComponentModel;
using System.Text.Json;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using Summerdawn.Evelyn.Assistant;

namespace Summerdawn.Evelyn.Api.Protocols;

/// <summary>
/// Creates the tools published by Evelyn's MCP endpoint.
/// </summary>
internal static class McpToolFactory
{
    /// <summary>
    /// Creates the MCP `ask_agent` tool backed by Evelyn's assistant agent.
    /// </summary>
    public static McpServerTool CreateAskAgent()
    {
        return McpServerTool.Create(AskAgentAsync, new()
        {
            Name = "ask_agent",
            Description = "Read-only. Asks Evelyn a question about the user's contacts, relationships, and interaction history. Include all context needed to answer the question."
        });
    }

    /// <summary>
    /// Creates the owner-only reporting tool.
    /// </summary>
    public static McpServerTool CreateTellAgent() => McpServerTool.Create(TellAgentAsync, new()
    {
        Name = "tell_agent",
        Description = "Record a lunch with one known contact. Pass the owner's exact message unchanged, including qualifications. Relay clarifications with the same ID."
    });

    private static async Task<string> TellAgentAsync(IServiceProvider services, RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken,
        [Description("The owner's verbatim lunch report or full-name reply.")] string message, string? conversationId = null)
    {
        if (!services.GetRequiredService<IInteractionWriteAccess>().IsOwner)
        {
            throw new McpException("Owner authentication required.");
        }

        if (request.Params?.Arguments?.Keys.Any(key => key is not ("message" or "conversationId")) is true)
        {
            throw new McpException("Only message and conversationId are supported. Nothing was saved.");
        }

        if (string.IsNullOrWhiteSpace(conversationId))
        {
            conversationId = $"lunch_{Guid.NewGuid():N}";
        }
        var capture = services.GetRequiredService<OwnerCaptureMiddleware>();
        var reply = await capture.HandleAsync("mcp", conversationId, message, cancellationToken);
        string answer = reply?.Answer ?? "I can only record a simple lunch with one known contact. Nothing was saved.";
        return JsonSerializer.Serialize(new { answer, conversationId }, JsonSerializerOptions.Web);
    }

    private static async Task<string> AskAgentAsync(
        IServiceProvider services,
        CancellationToken cancellationToken,
        [Description("The question to ask Evelyn in natural language.")] string question,
        [Description("The conversation ID returned by a previous call, when continuing that conversation.")] string? conversationId = null)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            throw new McpException("Question is required.");
        }

        // A local clarification ID is never a provider conversation ID.
        if (InteractionCapture.IsReport(question.Trim()) || conversationId?.StartsWith("lunch_", StringComparison.Ordinal) is true)
        {
            return JsonSerializer.Serialize(new { answer = "This tool is read-only. Continue the report with tell_agent.", conversationId }, JsonSerializerOptions.Web);
        }

        var assistantService = services.GetRequiredService<AssistantService>();
        var result = await assistantService.AskReadOnlyAsync(question, conversationId, cancellationToken);
        return JsonSerializer.Serialize(new { answer = result.Answer, conversationId = result.ConversationId }, JsonSerializerOptions.Web);
    }
}
