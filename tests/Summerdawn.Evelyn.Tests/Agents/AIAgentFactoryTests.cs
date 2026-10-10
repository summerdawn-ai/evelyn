using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryTests
{
    [Fact]
    public void AgentConfigs_ReferenceRegisteredTools()
    {
        foreach (var config in AIAgentFactory.AgentConfigs.Values)
        {
            Assert.All(config.Tools, tool => Assert.True(AIAgentFactory.Tools.ContainsKey(tool), $"Tool '{tool}' of agent '{config.Key}' is not registered."));
        }
    }
}
