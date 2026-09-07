using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryAgentConfigTests
{
    [Fact]
    public void FederatedQueryAgent_UsesOnlyItsConfiguredTools()
    {
        var federatedQueryConfig = AIAgentFactory.AgentConfigs[AgentKeys.FederatedQuery];

        Assert.Equal(["execute_sql", "get_grant_policy"], federatedQueryConfig.Tools);
        Assert.Equal("Prompts/federated-query-system-prompt.md", federatedQueryConfig.SystemPromptFile);
    }

    [Fact]
    public void QueryAgent_KeepsUnrestrictedSqlAndCanAskPeers()
    {
        var queryConfig = AIAgentFactory.AgentConfigs[AgentKeys.Query];

        Assert.Equal(["execute_sql", "ask_another_agent"], queryConfig.Tools);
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
