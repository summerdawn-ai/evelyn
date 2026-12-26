using System.Text.Json;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Selects default tools, validates variants before a run and binds tools for each turn.
/// </summary>
internal static class EvaluationTools
{
    private const string ProfileTool = "mock_public_profile";
    private const string PeerTool = "ask_another_agent";
    private const string WebSearch = "web_search";

    public static Dictionary<string, PreparedRun.Tool> Defaults(AgentConfig agent, AgentTypeDefinition role, string[] hosted,
        IServiceProvider services, Scenario.Case[] cases)
    {
        var tools = new Dictionary<string, PreparedRun.Tool>();
        // Peer calls must be enabled explicitly in a variant.
        foreach (string name in agent.Tools.Where(IsDatabaseLookup))
        {
            tools.Add(name, new(AIAgentFactory.Tools[name](services).Description));
        }
        if (cases.SelectMany(c => c.GetTurns()).Any(t => t.Input.Profiles is not null))
        {
            tools.Add(ProfileTool, new("Look up a public profile using the supplied LinkedIn URL."));
        }
        if (agent.AllowProviderTools && role.AllowedTools.Contains(WebSearch) && hosted.Contains(WebSearch))
        {
            tools.Add(WebSearch, new());
        }
        return tools;
    }

    public static void Resolve(PreparedRun run, Fixture fixture, IServiceProvider services, IAgentProviderDefinition provider)
    {
        var agent = AIAgentFactory.AgentConfigs[run.Agent];
        var tools = run.Configuration.Tools;
        foreach (var (name, spec) in tools)
        {
            if (name == WebSearch)
            {
                ValidateWebSearch(agent, provider, spec);
                continue;
            }

            if (name == ProfileTool)
            {
                ValidateProfiles(run, fixture);
                tools[name] = ResolveFunction(spec, CreateProfileLookup(fixture, []));
                continue;
            }

            if (agent.Tools.Contains(name) && (IsDatabaseLookup(name) || name == PeerTool))
            {
                tools[name] = ResolveFunction(spec, AIAgentFactory.Tools[name](services));
                continue;
            }

            throw new InvalidDataException($"Unsupported tool '{name}' for '{agent.Key}'.");
        }
    }

    public static List<AITool> Bind(PreparedRun.Settings config, Scenario.Input input, IServiceProvider services, Fixture fixture, CallTrace trace)
    {
        var tools = new List<AITool>();
        foreach (var (name, spec) in config.Tools)
        {
            if (name == WebSearch)
            {
                tools.Add(new HostedWebSearchTool());
                continue;
            }
            if (name == ProfileTool)
            {
                if (input.Profiles is { } profiles)
                {
                    tools.Add(new RecordedTool(CreateProfileLookup(fixture, profiles), spec.Description!, trace));
                }
                continue;
            }

            tools.Add(new RecordedTool(AIAgentFactory.Tools[name](services), spec.Description!, trace));
        }
        return tools;
    }

    private static bool IsDatabaseLookup(string name) =>
        name is "query_database" or "query_database_federation" or "query_database_attribution" or "query_database_deduplication";

    private static PreparedRun.Tool ResolveFunction(PreparedRun.Tool spec, AIFunction function)
    {
        // An empty peer tool override opts into the production description.
        string? description = spec.Description;
        if (function.Name == PeerTool && description is null)
        {
            description = function.Description;
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (spec.Parameters is { } schema && !JsonElement.DeepEquals(schema, function.JsonSchema))
        {
            throw new InvalidDataException($"Tool schema for '{function.Name}' differs from this build.");
        }
        return spec with { Description = description, Parameters = function.JsonSchema };
    }

    private static void ValidateWebSearch(AgentConfig agent, IAgentProviderDefinition provider, PreparedRun.Tool spec)
    {
        if (!agent.AllowProviderTools || provider.Type == AgentProviderType.Chat || !provider.Tools.Contains(WebSearch))
        {
            throw new InvalidDataException($"Agent '{agent.Key}' and its Responses provider must support web_search.");
        }
        if (spec.Description is not null || spec.Parameters is not null)
        {
            throw new InvalidDataException("The provider owns the web_search description and schema. Use an empty object to enable it.");
        }
    }

    private static void ValidateProfiles(PreparedRun run, Fixture fixture)
    {
        var turns = run.Cases.Values.SelectMany(c => c.GetTurns());
        foreach (string key in turns.SelectMany(t => t.Input!.Profiles ?? []))
        {
            if (!fixture.Profiles.ContainsKey(key))
            {
                throw new InvalidDataException($"Unknown fixture profile '{key}'.");
            }
        }
    }

    private static AIFunction CreateProfileLookup(Fixture fixture, string[] profiles)
    {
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
