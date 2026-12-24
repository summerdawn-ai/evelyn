using System.ComponentModel;
using System.Text.Json;

using ModelContextProtocol;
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
            Description = "Ask Evelyn about contacts, relationships, and interaction history. For follow-ups, include the conversationId returned by the previous call."
        });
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

        var assistantService = services.GetRequiredService<AssistantService>();
        var result = await assistantService.AskAsync(question, conversationId, cancellationToken);
        return JsonSerializer.Serialize(new { answer = result.Answer, conversationId = result.ConversationId }, JsonSerializerOptions.Web);
    }
}
