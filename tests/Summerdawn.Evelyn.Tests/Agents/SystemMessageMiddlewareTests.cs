using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Middleware;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class SystemMessageMiddlewareTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsyncAndRunStreamingAsync_PreserveInvocationModeAndAddCurrentSystemMessages(bool streaming)
    {
        var inner = new MiddlewareRecordingAgent();
        int builds = 0;
        var middleware = new SystemMessageMiddleware(
        [
            _ => Task.FromResult(new ChatMessage(ChatRole.System, $"Current policy {++builds}")),
        ]);
        var agent = inner.AsBuilder().Use(middleware.RunAsync, middleware.RunStreamingAsync).Build();

        for (int i = 0; i < 2; i++)
        {
            if (streaming)
            {
                await foreach (var update in agent.RunStreamingAsync("Question"))
                {
                    Assert.Equal("Answer", update.Text);
                }
            }
            else
            {
                Assert.Equal("Answer", (await agent.RunAsync("Question")).Text);
            }
        }

        Assert.Equal(streaming ? 0 : 2, inner.NormalCalls);
        Assert.Equal(streaming ? 2 : 0, inner.StreamingCalls);
        Assert.Equal(2, builds);
        Assert.Equal("Current policy 2", inner.InputMessages[0].Text);
        Assert.Equal("Question", inner.InputMessages[1].Text);
    }
}
