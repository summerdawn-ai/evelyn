using System.Text.Json;
using System.Text.Json.Nodes;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Resolves independent overrides before the first model call. A complete file replaces the baseline, including absent tools.
/// </summary>
internal sealed record Variant(string Name, string? File, PreparedRun Request, string DatabasePath)
{
    public static Variant[] Load(string prepared, string[] comparisons, bool noBase)
    {
        if (noBase && comparisons.Length == 0)
        {
            throw new ArgumentException("--no-base requires --compare.");
        }

        var original = Read(prepared);
        var baseline = Parse(original, prepared);
        string name = Path.GetFileNameWithoutExtension(prepared);
        var variants = new List<Variant>();
        if (!noBase)
        {
            variants.Add(new(name == "inputs" ? "base" : name, null, baseline, EvaluationFiles.RelativeTo(prepared, baseline.Database)));
        }

        foreach (string file in comparisons)
        {
            var changes = Read(file);
            PreparedRun request;
            bool complete = changes.ContainsKey("agent");
            if (complete)
            {
                request = Parse(changes, file);
                EnsureComparable(baseline, request);
            }
            else
            {
                // Patches can change the stimulus, never the ground truth or the population.
                if (changes.Any(x => x.Key is not ("configuration" or "cases")))
                {
                    throw new InvalidDataException($"Only configuration and cases can be patched in '{file}'.");
                }
                var merged = original.DeepClone().AsObject();
                if (changes.Remove("cases", out var patches))
                {
                    var cases = patches as JsonObject ?? throw new InvalidDataException("Patch cases by ID.");
                    foreach (var (id, patch) in cases)
                    {
                        PatchMessages(merged["cases"]?[id], patch, id);
                    }
                }
                Merge(merged, changes);
                request = Parse(merged, prepared);
                EnsureComparable(baseline, request);
            }

            variants.Add(new(Path.GetFileNameWithoutExtension(file), EvaluationFiles.Reference(file), request,
                EvaluationFiles.RelativeTo(complete ? file : prepared, request.Database)));
        }

        if (variants.DistinctBy(v => v.Name, StringComparer.OrdinalIgnoreCase).Count() != variants.Count)
        {
            throw new InvalidDataException("Run names must be unique. Rename conflicting input files.");
        }
        return [.. variants];
    }

    // Match by position so a message patch cannot replace expectations or add turns.
    private static void PatchMessages(JsonNode? target, JsonNode? patch, string id)
    {
        if (target is not JsonObject item || patch is not JsonObject fields)
        {
            throw new InvalidDataException($"Unknown or invalid case '{id}'.");
        }
        if (item["turns"] is JsonArray turns)
        {
            if (fields.Count != 1 || fields["turns"] is not JsonArray updates || updates.Count != turns.Count)
            {
                throw new InvalidDataException($"Provide one patch per turn for '{id}'.");
            }
            foreach (var (turn, update) in turns.Zip(updates))
            {
                PatchMessages(turn, update, id);
            }
            return;
        }
        if (fields.Any(p => p.Key != "messages" || p.Value is null))
        {
            throw new InvalidDataException($"Only messages of existing turns may change. Check case '{id}'.");
        }
        Merge(item, fields);
    }

    public static void EnsureComparable(PreparedRun baseline, PreparedRun other)
    {
        if (baseline.Agent != other.Agent || baseline.Cases.Count != other.Cases.Count)
        {
            throw new InvalidDataException("Compare the same agent and case IDs.");
        }
        foreach (var (id, item) in baseline.Cases)
        {
            if (!other.Cases.TryGetValue(id, out var candidate) || item.Turns?.Length != candidate.Turns?.Length ||
                !item.GetTurns().Zip(candidate.GetTurns(), SameExpectations).All(equal => equal))
            {
                throw new InvalidDataException($"Case '{id}' is missing or has different turns or expectations.");
            }
        }
        // Different data can be intentional when comparing checkouts. Warn after verifying the grading criteria still match.
        if (baseline.Hashes.Count != other.Hashes.Count || baseline.Hashes.Except(other.Hashes).Any())
        {
            Console.Error.WriteLine("Warning: the compared databases or profile fixtures differ.");
        }
    }

    private static bool SameExpectations(PreparedRun.Case left, PreparedRun.Case right) =>
        left.ExpectedBehavior == right.ExpectedBehavior &&
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(left.ExpectedResponse), JsonSerializer.SerializeToElement(right.ExpectedResponse)) &&
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(left.ExpectedOutput), JsonSerializer.SerializeToElement(right.ExpectedOutput));

    private static PreparedRun Parse(JsonObject data, string file)
    {
        var run = data.Deserialize<PreparedRun>(EvaluationFiles.Options)!;
        if (!AIAgentFactory.AgentConfigs.ContainsKey(run.Agent) || run.Cases.Count == 0)
        {
            throw new InvalidDataException($"Unknown agent or empty case set in '{file}'.");
        }
        var config = run.Configuration;
        ArgumentException.ThrowIfNullOrWhiteSpace(config.Model);
        ArgumentException.ThrowIfNullOrWhiteSpace(config.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(config.Instructions);
        foreach (var (name, message) in config.SystemMessages)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentException.ThrowIfNullOrWhiteSpace(message?.Content);
        }
        foreach (var (id, item) in run.Cases)
        {
            if (item.Turns is not null && (run.Agent is not (AgentKeys.Assistant or AgentKeys.Federation) || item.Turns.Length == 0 ||
                item.Input is not null || item.Messages is not null || item.ExpectedOutput is not null || item.ExpectedResponse is not null ||
                item.ExpectedBehavior is not null))
            {
                throw new InvalidDataException($"Case '{id}' must contain only a nonempty list of conversation turns.");
            }
            foreach (var turn in item.GetTurns())
            {
                if (turn?.Input is null || turn.Turns is not null || (item.Turns is not null && turn.Messages is null))
                {
                    throw new InvalidDataException($"Invalid prepared turn in case '{id}'.");
                }
                Scenario.Validate(id, turn.ExpectedOutput, turn.ExpectedResponse, turn.Messages);
            }
        }
        if (Path.IsPathRooted(run.Database) || run.Preparation.Scenario is { } scenario && Path.IsPathRooted(scenario))
        {
            throw new InvalidDataException("Database and scenario references must be relative.");
        }
        return run;
    }

    // Expand only known file properties in the declaring file, before merging, so inherited paths never change meaning.
    private static JsonObject Read(string path)
    {
        var data = EvaluationFiles.ReadAuthored<JsonObject>(path);
        if (data["configuration"] is JsonObject config)
        {
            Expand(config, "instructions");
            foreach (var tool in config["tools"]?.AsObject() ?? [])
            {
                Expand(tool.Value, "description");
            }
            foreach (var message in config["systemMessages"]?.AsObject() ?? [])
            {
                Expand(message.Value, "content");
            }
        }
        foreach (var item in data["cases"]?.AsObject() ?? [])
        {
            var turns = item.Value?["turns"]?.AsArray();
            foreach (var message in (turns?.AsEnumerable() ?? [item.Value]).SelectMany(t => t?["messages"]?.AsArray() ?? []))
            {
                Expand(message, "content");
            }
        }
        return data;

        void Expand(JsonNode? node, string key)
        {
            if (node is JsonObject obj && obj.Remove(key + "File", out var reference))
            {
                if (obj.ContainsKey(key) || reference is null)
                {
                    throw new InvalidDataException($"Specify either {key} or {key}File in '{path}'.");
                }
                obj[key] = System.IO.File.ReadAllText(EvaluationFiles.RelativeTo(path, reference.GetValue<string>()));
            }
        }
    }

    private static void Merge(JsonObject target, JsonObject patch)
    {
        // Merge named entries recursively. Null removes an entry and arrays replace the entire sequence, preserving message order.
        foreach (var (key, value) in patch)
        {
            if (value is null)
            {
                target.Remove(key);
            }
            else if (value is JsonObject fields && target[key] is JsonObject nested)
            {
                Merge(nested, fields);
            }
            else
            {
                target[key] = value.DeepClone();
            }
        }
    }
}
