namespace Summerdawn.Evelyn.Agents;

internal sealed record AgentsFileConfig
{
    public required AgentConfig[] Agents { get; init; }
}
