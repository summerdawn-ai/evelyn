using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Binds tool descriptions to read-only fixture functions. Installed MCP servers and federation actions stay disconnected.
/// </summary>
internal static class EvaluationTools
{
    private const string ProfileTool = "mock_public_profile";

    public static Dictionary<string, PreparedRun.Tool> Defaults(AgentConfig agent, AgentTypeDefinition role, string[] hosted,
        IServiceProvider services, Scenario.Case[] cases)
    {
        var tools = new Dictionary<string, PreparedRun.Tool>();
        // Limit local calls to known read-only lookups even if the production agent has additional tools.
        foreach (string name in agent.Tools.Where(IsLookup))
        {
            tools.Add(name, new(AIAgentFactory.Tools[name](services).Description));
        }
        if (cases.SelectMany(c => c.GetTurns()).Any(t => t.Input.Profiles is not null))
        {
            tools.Add(ProfileTool, new("Look up a public profile using the supplied LinkedIn URL."));
        }
        if (agent.AllowProviderTools && role.AllowedTools.Contains("web_search") && hosted.Contains("web_search"))
        {
            tools.Add("web_search", new());
        }
        return tools;
    }

    // Resolve the schema from this checkout. Text is frozen in the prepared file, implementations are deliberately local.
    public static void Resolve(PreparedRun run, Fixture fixture, IServiceProvider services, IAgentProviderDefinition provider)
    {
        var agent = AIAgentFactory.AgentConfigs[run.Agent];
        var tools = run.Configuration.Tools;
        foreach (var (name, spec) in tools)
        {
            if (name == "web_search")
            {
                if (!agent.AllowProviderTools || provider.Type == AgentProviderType.Chat || !provider.Tools.Contains(name))
                {
                    throw new InvalidDataException($"Agent '{agent.Key}' and its Responses provider must support web_search.");
                }
                if (spec.Description is not null || spec.Parameters is not null)
                {
                    throw new InvalidDataException("The provider owns the web_search description and schema. Use an empty object to enable it.");
                }
                continue;
            }

            // Validate all referenced snapshots before paying for a run. Each case later gets only its own profiles.
            if (name == ProfileTool)
            {
                foreach (string key in run.Cases.Values.SelectMany(c => c.GetTurns()).SelectMany(t => t.Input!.Profiles ?? []))
                {
                    if (!fixture.Profiles.ContainsKey(key))
                    {
                        throw new InvalidDataException($"Unknown fixture profile '{key}'.");
                    }
                }
            }
            else if (!IsLookup(name) || !agent.Tools.Contains(name))
            {
                throw new InvalidDataException($"Unsupported tool '{name}' for '{agent.Key}'.");
            }
            ArgumentException.ThrowIfNullOrWhiteSpace(spec.Description);
            var function = Create(name, services, fixture, []);
            if (spec.Parameters is { } schema && !JsonElement.DeepEquals(schema, function.JsonSchema))
            {
                throw new InvalidDataException($"Tool schema for '{name}' differs from this build.");
            }
            tools[name] = spec with { Parameters = function.JsonSchema };
        }
    }

    public static List<AITool> Bind(PreparedRun.Settings config, Scenario.Input input, IServiceProvider services, Fixture fixture, CallTrace trace)
    {
        var tools = new List<AITool>();
        foreach (var (name, spec) in config.Tools)
        {
            if (name == "web_search")
            {
                tools.Add(new HostedWebSearchTool());
            }
            else if (name != ProfileTool || input.Profiles is not null)
            {
                tools.Add(new RecordedTool(Create(name, services, fixture, input.Profiles ?? []), spec.Description!, trace));
            }
        }
        return tools;
    }

    private static bool IsLookup(string name) =>
        name is "query_database" or "query_database_federation" or "query_database_attribution" or "query_database_deduplication";

    private static AIFunction Create(string name, IServiceProvider services, Fixture fixture, string[] profiles)
    {
        if (name != ProfileTool)
        {
            return AIAgentFactory.Tools[name](services);
        }

        // A missing fixture is an unavailable profile. Never fall back to a live profile lookup.
        string Lookup(string profileUrl)
        {
            foreach (string id in profiles)
            {
                var profile = fixture.Profiles[id];
                if (string.Equals(profile.GetProperty("linkedinUrl").GetString(), profileUrl, StringComparison.OrdinalIgnoreCase))
                {
                    return profile.GetRawText();
                }
            }
            return "No matching profile is available.";
        }

        return AIFunctionFactory.Create(Lookup, ProfileTool);
    }
}
