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
                if (changes.ContainsKey("cases"))
                {
                    var cases = changes["cases"] as JsonObject ?? throw new InvalidDataException("Patch cases by ID.");
                    foreach (var (id, item) in cases)
                    {
                        if (!baseline.Cases.ContainsKey(id) || item is not JsonObject patch || patch.Any(p => p.Key != "messages" || p.Value is null))
                        {
                            throw new InvalidDataException($"Only messages of existing cases may change. Check '{id}' in '{file}'.");
                        }
                    }
                }

                // Start each patch from the original input so changing the order of variants cannot change their requests.
                var merged = original.DeepClone().AsObject();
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

    public static void EnsureComparable(PreparedRun baseline, PreparedRun other)
    {
        if (baseline.Agent != other.Agent || baseline.Cases.Count != other.Cases.Count)
        {
            throw new InvalidDataException("Compare the same agent and case IDs.");
        }
        foreach (var (id, item) in baseline.Cases)
        {
            if (!other.Cases.TryGetValue(id, out var candidate) || item.ExpectedBehavior != candidate.ExpectedBehavior
                || !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(item.ExpectedResponse), JsonSerializer.SerializeToElement(candidate.ExpectedResponse))
                || !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(item.ExpectedOutput), JsonSerializer.SerializeToElement(candidate.ExpectedOutput)))
            {
                throw new InvalidDataException($"Case '{id}' is missing or has different expectations.");
            }
        }
        // Different data can be intentional when comparing checkouts. Warn after verifying the grading criteria still match.
        if (baseline.Hashes.Count != other.Hashes.Count || baseline.Hashes.Except(other.Hashes).Any())
        {
            Console.Error.WriteLine("Warning: the compared databases or profile fixtures differ.");
        }
    }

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
            Scenario.Validate(id, item.ExpectedOutput, item.ExpectedResponse);
            if (item.Messages is { } messages && (messages.LastOrDefault()?.Role != "user" ||
                messages.Any(m => m.Role is not ("system" or "user" or "assistant") || string.IsNullOrWhiteSpace(m.Content))))
            {
                throw new InvalidDataException($"Case '{id}' needs valid chat messages ending with a user message.");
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
            foreach (var message in item.Value?["messages"]?.AsArray() ?? [])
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
