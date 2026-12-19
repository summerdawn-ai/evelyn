using System.Diagnostics;
using System.Text.Json;

using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Applies the prepared description and captures local tool evidence at the function boundary.
/// </summary>
internal sealed class RecordedTool(AIFunction function, string description, CallTrace trace) : DelegatingAIFunction(function)
{
    public override string Description => description;

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var input = JsonSerializer.SerializeToElement(arguments);
        var clock = Stopwatch.StartNew();
        try
        {
            object? result = await base.InvokeCoreAsync(arguments, cancellationToken);
            // Store JSON results as structured evidence while returning the original value to the agent.
            var evidence = JsonSerializer.SerializeToElement(result);
            if (evidence.ValueKind == JsonValueKind.String && evidence.GetString() is { } text && (text.StartsWith('[') || text.StartsWith('{')))
            {
                evidence = JsonSerializer.Deserialize<JsonElement>(text);
            }
            trace.Calls.Add(new(trace.Rounds.Count, Name, input, evidence, clock.ElapsedMilliseconds));
            return result;
        }
        catch (Exception ex)
        {
            trace.Calls.Add(new(trace.Rounds.Count, Name, input, null, clock.ElapsedMilliseconds, ex.Message));
            throw;
        }
    }
}
