using System.Text.Json;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Records one execution. The request includes the resolved texts and schemas, independent of subsequent file edits.
/// </summary>
internal sealed record RunReport(RunReport.Invocation Execution, PreparedRun Request, Dictionary<string, RunReport.Answer> Answers)
{
    public sealed record Invocation(string Name, string BaseFile, Provenance ExecutedFrom, DateTimeOffset StartedUtc, string? VariantFile = null)
    {
        public DateTimeOffset? CompletedUtc { get; set; }
        public long DurationMs { get; set; }
    }

    public sealed record Answer(string Status, string[]? Tools = null, List<Round>? Rounds = null, List<ToolCall>? ToolCalls = null, long DurationMs = 0,
        string? FinalMessage = null, JsonElement? Output = null, string[]? FailedChecks = null, string? Error = null, Answer[]? Turns = null)
    {
        private IEnumerable<Round> AllRounds => Turns is null ? Rounds! : Turns.SelectMany(t => t.Rounds!);
        private IEnumerable<ToolCall> AllCalls => Turns is null ? ToolCalls! : Turns.SelectMany(t => t.ToolCalls!);

        public long? InputTokens => Sum(r => r.InputTokens);
        public long? OutputTokens => Sum(r => r.OutputTokens);
        public long? TotalTokens => Sum(r => r.TotalTokens ?? r.InputTokens + r.OutputTokens);
        public long ModelMs => AllRounds.Sum(r => r.DurationMs);
        public long DatabaseMs => AllCalls.Where(c => c.Name.StartsWith("query_database", StringComparison.Ordinal)).Sum(c => c.DurationMs ?? 0);
        public int Retries => AllRounds.Sum(r => r.Retries);
        public int ToolRounds => Turns?.Sum(t => t.ToolRounds) ?? ToolCalls!.Select(c => c.Round).Distinct().Count();

        /// <summary>
        /// Counts calls across the entire case without duplicating their payloads in the report.
        /// </summary>
        public int CountCalls() => AllCalls.Count();

        /// <summary>
        /// Returns the replies in turn order for variant comparisons.
        /// </summary>
        public IEnumerable<string?> Replies() => Turns?.Select(t => t.FinalMessage) ?? [FinalMessage];

        // A missing count in any round makes the total unknown. A partial sum would understate usage.
        private long? Sum(Func<Round, long?> selector) => !AllRounds.Any() || AllRounds.Any(r => selector(r) is null) ? null : AllRounds.Sum(selector);
    }

    public sealed record Round(int Number, long DurationMs, string[] IntermediateMessages, string? Model = null, long? InputTokens = null,
        long? OutputTokens = null, long? TotalTokens = null, int Retries = 0, string? Error = null);

    public sealed record ToolCall(int Round, string Name, JsonElement Arguments, JsonElement? Result = null, long? DurationMs = null, string? Error = null);
}
