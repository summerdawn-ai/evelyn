using System.Runtime.CompilerServices;
using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Tests.Agents;

internal sealed class MiddlewareRecordingAgent : AIAgent
{
    public int NormalCalls { get; private set; }
    public int StreamingCalls { get; private set; }
    public ChatMessage[] InputMessages { get; private set; } = [];
    public AgentResponse Response { get; init; } = new(new ChatMessage(ChatRole.Assistant, "Answer"));
    public Exception? NormalException { get; init; }
    public IReadOnlyList<AgentResponseUpdate> Updates { get; init; } =
        [new AgentResponseUpdate { Role = ChatRole.Assistant, Contents = [new TextContent("Answer")] }];

    protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<AgentSession>(new TestSession());

    protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(JsonSerializer.SerializeToElement(new { }));

    protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedSession, JsonSerializerOptions? jsonSerializerOptions,
        CancellationToken cancellationToken) =>
        CreateSessionCoreAsync(cancellationToken);

    protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, CancellationToken cancellationToken)
    {
        NormalCalls++;
        InputMessages = messages.ToArray();
        return NormalException is { } exception ? Task.FromException<AgentResponse>(exception) : Task.FromResult(Response);
    }

    protected override async IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        StreamingCalls++;
        InputMessages = messages.ToArray();
        await Task.CompletedTask;
        foreach (var update in Updates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return update;
        }
    }

    private sealed class TestSession : AgentSession;
}
