using System.ClientModel;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Middleware;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ClientStreamingErrorMiddlewareTests
{
    [Theory]
    [InlineData("rate_limit_exceeded")]
    [InlineData("server_error")]
    public async Task RunStreamingAsync_RecognizedError_ThrowsWithProviderDetailsAfterPreservingEarlierUpdates(string errorCode)
    {
        var partial = new AgentResponseUpdate { Contents = [new TextContent("Partial answer")] };
        var inner = new MiddlewareRecordingAgent
        {
            Updates =
            [
                partial,
                new AgentResponseUpdate
                {
                    Contents = [new ErrorContent("Recoverable warning") { ErrorCode = "warning" }, new ErrorContent("Provider failure") { ErrorCode = errorCode }],
                },
                new AgentResponseUpdate { Contents = [new TextContent("Must not be returned")] },
            ],
        };
        var agent = inner.AsBuilder().Use(ClientStreamingErrorMiddleware.RunAsync, ClientStreamingErrorMiddleware.RunStreamingAsync).Build();
        var received = new List<AgentResponseUpdate>();

        var exception = await Assert.ThrowsAsync<ClientStreamingException>(async () =>
        {
            await foreach (var update in agent.RunStreamingAsync("Question"))
            {
                received.Add(update);
            }
        });

        Assert.Equal(errorCode, exception.ErrorCode);
        Assert.Equal("Provider failure", exception.Message);
        Assert.Same(partial, Assert.Single(received));
        Assert.Equal(1, inner.StreamingCalls);
        Assert.Equal(0, inner.NormalCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("recoverable_warning")]
    public async Task RunStreamingAsync_UnrecognizedError_PreservesContentAndContinues(string? errorCode)
    {
        var warning = new AgentResponseUpdate { Contents = [new ErrorContent("Warning") { ErrorCode = errorCode }] };
        var answer = new AgentResponseUpdate { Contents = [new TextContent("Answer")] };
        var inner = new MiddlewareRecordingAgent { Updates = [warning, answer] };
        var agent = inner.AsBuilder().Use(ClientStreamingErrorMiddleware.RunAsync, ClientStreamingErrorMiddleware.RunStreamingAsync).Build();
        var received = new List<AgentResponseUpdate>();

        await foreach (var update in agent.RunStreamingAsync("Question"))
        {
            received.Add(update);
        }

        Assert.Equal(2, received.Count);
        Assert.Same(warning, received[0]);
        Assert.Same(answer, received[1]);
    }

    [Fact]
    public async Task RunAsync_PreservesNonStreamingResponseWithoutInterpretingErrorContent()
    {
        var expected = new AgentResponse(new ChatMessage(ChatRole.Assistant, [new ErrorContent("Provider message") { ErrorCode = "server_error" }]));
        var inner = new MiddlewareRecordingAgent { Response = expected };
        var agent = inner.AsBuilder().Use(ClientStreamingErrorMiddleware.RunAsync, ClientStreamingErrorMiddleware.RunStreamingAsync).Build();

        var response = await agent.RunAsync("Question");

        Assert.Same(expected, response);
        Assert.Equal(1, inner.NormalCalls);
        Assert.Equal(0, inner.StreamingCalls);
    }

    [Fact]
    public async Task RunAsync_PreservesOriginalHttpException()
    {
        var expected = new ClientResultException("HTTP 429 provider failure");
        var inner = new MiddlewareRecordingAgent { NormalException = expected };
        var agent = inner.AsBuilder().Use(ClientStreamingErrorMiddleware.RunAsync, ClientStreamingErrorMiddleware.RunStreamingAsync).Build();

        var exception = await Assert.ThrowsAsync<ClientResultException>(() => agent.RunAsync("Question"));

        Assert.Same(expected, exception);
        Assert.Equal(1, inner.NormalCalls);
        Assert.Equal(0, inner.StreamingCalls);
    }

    [Fact]
    public async Task RunStreamingAsync_PreservesCancellation()
    {
        var inner = new MiddlewareRecordingAgent();
        var agent = inner.AsBuilder().Use(ClientStreamingErrorMiddleware.RunAsync, ClientStreamingErrorMiddleware.RunStreamingAsync).Build();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var update in agent.RunStreamingAsync("Question", cancellationToken: cancellation.Token))
            {
                Assert.Fail("A canceled run must not emit an update.");
            }
        });

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }
}
