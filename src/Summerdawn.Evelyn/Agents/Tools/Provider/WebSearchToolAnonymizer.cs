using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Anonymizes activity of the provider-side web search tool.
/// </summary>
internal static class WebSearchToolAnonymizer
{
    /// <summary>
    /// Replaces web search calls and results with safe protocol-visible content.
    /// </summary>
    internal static AIContent Anonymize(AIContent content) =>
        content switch
        {
            WebSearchToolCallContent call => new WebSearchToolCallContent(call.CallId),
            WebSearchToolResultContent result => new WebSearchToolResultContent(result.CallId),
            _ => content,
        };
}
