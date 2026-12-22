using Microsoft.Extensions.Configuration;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Provides extension methods for <see cref="IConfigurationSection"/>.
/// </summary>
public static class ConfigurationSectionExtensions
{
    /// <summary>
    /// Reads the supplied Evelyn section and its named agent providers.
    /// </summary>
    public static EvelynSection GetEvelynSection(this IConfigurationSection section)
    {
        var settings = new EvelynSection();

        // Prepopulate the dictionary with concrete providers because the binder cannot instantiate IAgentProviderDefinition.
        foreach (var child in section.GetSection("Agents:Providers").GetChildren())
        {
            settings.Agents.Providers[child.Key] = CreateProvider(child);
        }

        section.Bind(settings);
        return settings;
    }

    /// <summary>
    /// Binds a single named provider independently of other Evelyn settings.
    /// </summary>
    public static IAgentProviderDefinition GetAgentProviderDefinition(this IConfigurationSection section)
    {
        var provider = CreateProvider(section);
        section.Bind(provider);
        return provider;
    }

    private static IAgentProviderDefinition CreateProvider(IConfigurationSection section) =>
        section.GetValue<AgentProviderType?>("Type") switch
        {
            AgentProviderType.Chat => new ChatProviderDefinition(),
            AgentProviderType.Responses => new ResponsesProviderDefinition(),
            AgentProviderType.FoundryProject => new FoundryProjectProviderDefinition(),
            _ => throw new InvalidOperationException($"Missing or unsupported '{section.Path}:Type'."),
        };
}
