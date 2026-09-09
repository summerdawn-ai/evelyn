using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Middleware;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryAgentConfigTests
{
    [Fact]
    public void FederationPeersPrompt_ListsConfiguredPeersWithoutCredentials()
    {
        string prompt = FederationSystemMessageBuilder.BuildPeersText(
        [
            new FederationSystemMessageBuilder.FederationPeerPromptEntry("primary-instance", "Contacts approved by the owner"),
        ]);

        Assert.Contains("primary-instance", prompt);
        Assert.Contains("Contacts approved by the owner", prompt);
        Assert.DoesNotContain("ApiKey", prompt);
        Assert.DoesNotContain("EndpointUrl", prompt);
    }

    [Fact]
    public void FederationPeersPrompt_ExplainsWhenNoPeersAreConfigured()
    {
        string prompt = FederationSystemMessageBuilder.BuildPeersText([]);

        Assert.Contains("No external sharing peers are currently configured.", prompt);
        Assert.Contains("Do not call ask_another_agent.", prompt);
    }

    [Fact]
    public void AllConfiguredTools_AreRegisteredInTheToolRegistry()
    {
        foreach (var config in AIAgentFactory.AgentConfigs.Values)
        {
            Assert.All(config.Tools, tool => Assert.True(AIAgentFactory.Tools.ContainsKey(tool), $"Tool '{tool}' of agent '{config.Key}' is not registered."));
        }
    }
}
