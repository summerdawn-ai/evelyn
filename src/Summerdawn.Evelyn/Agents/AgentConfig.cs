namespace Summerdawn.Evelyn.Agents;

internal sealed record AgentConfig
{
    public required string Key { get; init; }
    public required AgentType Type { get; init; }
    public required string Description { get; init; }
    public string? SystemPrompt { get; init; }
    public string? SystemPromptFile { get; init; }
    public string[] SystemMessages { get; init; } = [];
    public required string[] Tools { get; init; }
}
