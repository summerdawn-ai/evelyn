namespace Summerdawn.Evelyn.Services.Agents;

internal sealed record AgentConfig
{
    public required string Key { get; init; }
    public required string Description { get; init; }
    public required string Model { get; init; }
    public string? SystemPrompt { get; init; }
    public string? SystemPromptFile { get; init; }
    public required string[] Tools { get; init; }
}

internal sealed record AgentsFileConfig
{
    public required AgentConfig[] Agents { get; init; }
}
