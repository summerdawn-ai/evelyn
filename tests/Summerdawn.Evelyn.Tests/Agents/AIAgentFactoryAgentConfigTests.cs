using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryAgentConfigTests
{
    [Fact]
    public void ShareAgent_UsesOnlyRestrictedShareTools()
    {
        var shareConfig = AIAgentFactory.AgentConfigs[AgentKeys.Share];

        Assert.Equal(["execute_sql_restricted", "get_share_policy"], shareConfig.Tools);
        Assert.Equal("Prompts/share-system-prompt.md", shareConfig.SystemPromptFile);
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
