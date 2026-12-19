using System.Diagnostics;
using System.Text.Json;

using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Observes each provider round inside the function loop. Never serialize raw SDK objects, reasoning or headers.
/// </summary>
internal sealed class CallTrace(IChatClient client, Func<int>? attempts) : DelegatingChatClient(client)
{
    public List<RunReport.Round> Rounds { get; } = [];
    public List<RunReport.ToolCall> Calls { get; } = [];
    public string? FinalMessage { get; private set; }

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        int number = Rounds.Count + 1;
        // The HTTP counter spans the whole run. Subtract the first attempt of this round to count only retries.
        int start = attempts?.Invoke() ?? 0;
        int Retries() => Math.Max(0, (attempts?.Invoke() ?? 0) - start - 1);
        ChatResponse response;
        try
        {
            response = await base.GetResponseAsync(messages, options, cancellationToken);
        }
        catch (Exception ex)
        {
            Rounds.Add(new(number, clock.ElapsedMilliseconds, [], Retries: Retries(), Error: ex.GetType().Name));
            throw;
        }

        var contents = response.Messages.SelectMany(m => m.Contents).ToArray();
        var visible = response.Messages.Where(m => m.Role == ChatRole.Assistant)
            .Select(m => string.Concat(m.Contents.OfType<TextContent>().Select(t => t.Text))).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        // A preamble in a tool round is never the final answer. Parsing ChatResponse.Text would join it to the answer.
        if (!contents.OfType<FunctionCallContent>().Any(c => !c.InformationalOnly) && visible.Count > 0)
        {
            FinalMessage = visible[^1];
            visible.RemoveAt(visible.Count - 1);
        }
        var usage = response.Usage;
        Rounds.Add(new(number, clock.ElapsedMilliseconds, [.. visible], response.ModelId, usage?.InputTokenCount, usage?.OutputTokenCount,
            usage?.TotalTokenCount, Retries()));

        // Hosted search bypasses local functions. Pair calls with the evidence the provider chose to return.
        foreach (var call in contents.OfType<WebSearchToolCallContent>())
        {
            var result = contents.OfType<WebSearchToolResultContent>().FirstOrDefault(r => r.CallId == call.CallId);
            string?[]? outputs = result?.Outputs?.Select(c => c switch { TextContent text => text.Text, UriContent uri => uri.Uri.ToString(), _ => null })
                .Where(s => s is not null).ToArray();
            Calls.Add(new(number, "web_search", JsonSerializer.SerializeToElement(new { queries = call.Queries }),
                outputs is null ? null : JsonSerializer.SerializeToElement(outputs), null));
        }
        return response;
    }
}
