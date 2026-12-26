using System.Diagnostics;
using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Executes an isolated conversation using only the saved messages and explicitly selected tools.
/// </summary>
internal sealed class AgentRunner(Fixture fixture, IServiceProvider services, Func<int>? attempts = null)
{
    /// <summary>
    /// Runs one case with fresh history and a separate trace for each turn.
    /// </summary>
    public async Task<RunReport.Answer> RunAsync(PreparedRun run, PreparedRun.Case item, Func<IChatClient> createClient, CancellationToken token)
    {
        var history = new List<ChatMessage>();
        var answers = new List<RunReport.Answer>();
        foreach (var turn in item.GetTurns())
        {
            var answer = await RunTurnAsync(run, turn, history, createClient(), token);
            answers.Add(answer);
            // Continue after a wrong answer so subsequent turns can recover. A failed request has no reply to continue from.
            if (answer.Status is "agent-error" or "invalid-output")
            {
                break;
            }
        }

        if (item.Turns is null)
        {
            return answers[0];
        }

        string status = answers[^1].Status switch
        {
            "agent-error" or "invalid-output" => answers[^1].Status,
            _ when answers.Any(a => a.Status == "mismatch") => "mismatch",
            _ when answers.All(a => a.Status == "passed") => "passed",
            _ => "answered"
        };
        return new(status, DurationMs: answers.Sum(a => a.DurationMs), Error: answers[^1].Error, Turns: [.. answers]);
    }

    private async Task<RunReport.Answer> RunTurnAsync(PreparedRun run, PreparedRun.Case item, List<ChatMessage> history, IChatClient provider,
        CancellationToken token)
    {
        var config = run.Configuration;
        // Place the recorder inside the tool loop so it sees each provider round and its token counts.
        var trace = new CallTrace(provider, attempts);
        using var client = new FunctionInvokingChatClient(trace)
        {
            IncludeDetailedErrors = AIAgentFactory.AgentConfigs[run.Agent].IncludeDetailedToolErrors,
            AllowConcurrentInvocation = false
        };
        var tools = EvaluationTools.Bind(config, item.Input!, services, fixture, trace);
        var options = new ChatOptions
        {
            Instructions = config.Instructions,
            AllowMultipleToolCalls = true,
            Tools = tools,
            Reasoning = new ReasoningOptions { Effort = config.ReasoningEffort }
        };
        // Replay the saved message order without regenerating system context from the current checkout.
        var added = item.Messages!.Select(m => new ChatMessage(new ChatRole(m.Role), m.Content)).ToArray();
        var messages = config.SystemMessages.Values.Select(m => new ChatMessage(ChatRole.System, m.Content)).Concat(history).Concat(added).ToList();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var clock = Stopwatch.StartNew();
        bool structured = AIAgentFactory.AgentConfigs[run.Agent].Type == AgentType.Pipeline;
        RunReport.Answer Result(string status, JsonElement? output = null, string[]? failed = null, string? error = null) =>
            new(status, [.. tools.Select(t => t.Name)], trace.Rounds, trace.Calls, clock.ElapsedMilliseconds, trace.FinalMessage, structured ? output : null, failed, error);

        try
        {
            var response = await client.GetResponseAsync(messages, options, timeout.Token);
            // Match ConversationSessionAdapter. Keep tool calls and results, but supply system messages afresh on each turn.
            history.AddRange(added.Concat(response.Messages).Where(m => m.Role != ChatRole.System));
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            // Provider exceptions can contain endpoint details or headers.
            return Result("agent-error", error: ex.GetType().Name);
        }

        // Reject responses the production parser cannot consume, even when the case has no exact checks.
        if (trace.FinalMessage is not { } text || !OutputChecks.CanParse(run.Agent, text))
        {
            return Result("invalid-output");
        }

        try
        {
            var output = structured
                ? JsonSerializer.Deserialize<JsonElement>(text) : JsonSerializer.SerializeToElement(text);
            if (item.ExpectedOutput is not { } exact)
            {
                return Result("answered", output);
            }
            string[] failed = [.. OutputChecks.Mismatches(exact, output)];
            return Result(failed.Length == 0 ? "passed" : "mismatch", output, failed);
        }
        catch (JsonException)
        {
            return Result("invalid-output");
        }
    }
}
