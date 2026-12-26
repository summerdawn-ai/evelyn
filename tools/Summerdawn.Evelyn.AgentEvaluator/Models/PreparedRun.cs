using System.Text.Json;

using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Freezes a single agent's configuration and messages. Only the database and provider connection are resolved at execution.
/// </summary>
internal sealed record PreparedRun(string Agent, string Database, PreparedRun.Settings Configuration, Dictionary<string, PreparedRun.Case> Cases,
    Dictionary<string, string> Hashes, Provenance Preparation)
{
    public sealed record Case(Scenario.Input? Input = null, JsonElement? ExpectedOutput = null, JsonElement? ExpectedResponse = null,
        Message[]? Messages = null, string? ExpectedBehavior = null, Case[]? Turns = null)
    {
        /// <summary>
        /// Returns the ordered turns, treating a flat case as a single turn.
        /// </summary>
        public Case[] GetTurns() => Turns ?? [this];

        /// <summary>
        /// Indicates whether preparation produced a prompt for this case.
        /// </summary>
        public bool IsEligible() => Turns is not null || Messages is not null;
    }

    public sealed record Message(string Role, string Content);

    public sealed record Context(string Content);

    public sealed record Tool(string? Description = null, JsonElement? Parameters = null);

    public sealed record Settings(string Provider, string Model, string Instructions, Dictionary<string, Context> SystemMessages,
        Dictionary<string, Tool> Tools, ReasoningEffort? ReasoningEffort = null);
}
