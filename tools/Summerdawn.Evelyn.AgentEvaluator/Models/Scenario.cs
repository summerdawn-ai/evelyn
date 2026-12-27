using System.Text.Json;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Describes the shared fixture and the cases for one production agent.
/// </summary>
internal sealed record Scenario(string Agent, string Database, Scenario.Case[] Cases, string? Context = null, string? Grant = null,
    Scenario.OwnerData? Owner = null)
{
    public sealed record OwnerData(string[] Names, string[] EmailAddresses, string[] ProfileUrls);

    public sealed record Case(string Id, Input? Input = null, JsonElement? ExpectedOutput = null, JsonElement? ExpectedResponse = null,
        string? ExpectedBehavior = null, Turn[]? Turns = null)
    {
        /// <summary>
        /// Enumerates the case without changing its authored shape.
        /// </summary>
        public Turn[] GetTurns() => Turns ?? [new(Input!, ExpectedOutput, ExpectedResponse, ExpectedBehavior)];
    }

    /// <summary>
    /// Represents one input and its grading criteria within a conversation.
    /// </summary>
    public sealed record Turn(Input Input, JsonElement? ExpectedOutput = null, JsonElement? ExpectedResponse = null, string? ExpectedBehavior = null);

    public sealed record Input(string? Question = null, string? ContactId = null, string? InteractionId = null, string? IdentityId = null,
        string[]? Profiles = null, PreparedRun.Message[]? Messages = null);

    /// <summary>
    /// Checks expectations and message history for both authored and prepared cases.
    /// </summary>
    public static void Validate(string id, JsonElement? output, JsonElement? response, PreparedRun.Message[]? messages)
    {
        if (output is null && response is null)
        {
            throw new InvalidDataException($"{id} needs expectedOutput or expectedResponse.");
        }

        if (output is { } exact && response is { } approximate)
        {
            CheckDistinct(id, exact, approximate);
        }

        if (messages is not null && (messages.LastOrDefault()?.Role != "user" ||
            messages.Any(m => m?.Role is not ("system" or "user" or "assistant") || string.IsNullOrWhiteSpace(m.Content))))
        {
            throw new InvalidDataException($"Case '{id}' needs valid chat messages ending with a user message.");
        }
    }

    private static void CheckDistinct(string path, JsonElement exact, JsonElement approximate)
    {
        if (exact.ValueKind != JsonValueKind.Object || approximate.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{path} cannot be both exact and approximate.");
        }

        foreach (var field in exact.EnumerateObject())
        {
            if (approximate.TryGetProperty(field.Name, out var other))
            {
                CheckDistinct($"{path}.{field.Name}", field.Value, other);
            }
        }
    }

    public Case[] SelectCases(string[] ids)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Database);
        if (Cases.Length == 0 || Cases.Any(c => string.IsNullOrWhiteSpace(c.Id)) || Cases.DistinctBy(c => c.Id).Count() != Cases.Length)
        {
            throw new InvalidDataException("Provide at least one case with a unique, nonempty ID per case.");
        }

        foreach (var item in Cases)
        {
            if (item.Turns is not null && (Agent is not (AgentKeys.Assistant or AgentKeys.Federation) || item.Turns.Length == 0 ||
                item.Input is not null || item.ExpectedOutput is not null || item.ExpectedResponse is not null || item.ExpectedBehavior is not null))
            {
                throw new InvalidDataException($"Case '{item.Id}' needs either a single input with expectations or a nonempty list of conversation turns.");
            }
            foreach (var turn in item.GetTurns())
            {
                if (turn?.Input is null)
                {
                    throw new InvalidDataException($"Case '{item.Id}' needs an input for each turn.");
                }
                Validate(item.Id, turn.ExpectedOutput, turn.ExpectedResponse, turn.Input.Messages);
            }
        }

        if (ids.Except(Cases.Select(c => c.Id)).FirstOrDefault() is { } unknown)
        {
            throw new InvalidDataException($"Unknown case '{unknown}'.");
        }
        return ids.Length == 0 ? Cases : [.. Cases.Where(c => ids.Contains(c.Id))];
    }
}
