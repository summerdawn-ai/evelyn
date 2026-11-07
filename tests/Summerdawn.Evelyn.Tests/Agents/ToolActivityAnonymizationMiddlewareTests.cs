using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Middleware;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ToolActivityAnonymizationMiddlewareTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsyncAndRunStreamingAsync_PreserveInvocationMode(bool streaming)
    {
        var inner = new MiddlewareRecordingAgent();
        var agent = inner.AsBuilder().Use(ToolActivityAnonymizationMiddleware.RunAsync, ToolActivityAnonymizationMiddleware.RunStreamingAsync).Build();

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
        Assert.Equal("Question", Assert.Single(inner.InputMessages).Text);
    }

    [Theory]
    [InlineData("query_database_deduplication")]
    [InlineData("query_database_attribution")]
    public async Task RunAsync_AnonymizesToolCallsAndResultsWithoutDroppingResponseMetadata(string toolName)
    {
        var call = new FunctionCallContent("call-1", toolName, new Dictionary<string, object?> { ["query"] = "private SQL" });
        var result = new FunctionResultContent("call-1", "private rows");
        var expected = new AgentResponse(
        [
            new ChatMessage(ChatRole.Assistant, [call]),
            new ChatMessage(ChatRole.Tool, [result]),
            new ChatMessage(ChatRole.Assistant, "Answer"),
        ])
        {
            ResponseId = "response-1",
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 10, OutputTokenCount = 5 },
        };
        var inner = new MiddlewareRecordingAgent { Response = expected };
        var originalMessages = expected.Messages.ToArray();
        var agent = inner.AsBuilder().Use(ToolActivityAnonymizationMiddleware.RunAsync, ToolActivityAnonymizationMiddleware.RunStreamingAsync).Build();

        var response = await agent.RunAsync("Question");

        Assert.Same(expected, response);
        Assert.Equal("response-1", response.ResponseId);
        Assert.Equal(ChatFinishReason.Stop, response.FinishReason);
        Assert.Equal(10, response.Usage!.InputTokenCount);
        Assert.Empty(Assert.IsType<FunctionCallContent>(response.Messages[0].Contents[0]).Arguments!);
        Assert.Equal(string.Empty, Assert.IsType<FunctionResultContent>(response.Messages[1].Contents[0]).Result);
        Assert.Equal("private SQL", Assert.IsType<FunctionCallContent>(originalMessages[0].Contents[0]).Arguments!["query"]);
        Assert.Equal("private rows", Assert.IsType<FunctionResultContent>(originalMessages[1].Contents[0]).Result);
        Assert.Equal("Answer", response.Text);
        Assert.Equal(1, inner.NormalCalls);
        Assert.Equal(0, inner.StreamingCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsyncAndRunStreamingAsync_AnonymizeWebSearchQueriesAndResults(bool streaming)
    {
        var searchCall = new WebSearchToolCallContent("search-1") { Queries = ["private query with profile URL"] };
        var searchResult = new WebSearchToolResultContent("search-1")
        {
            Outputs = [new UriContent("https://example.com/private-search-result", "text/html")]
        };
        var finalAnswer = new TextContent("Verified answer with https://example.com/citation.");
        var inner = new MiddlewareRecordingAgent
        {
            Response = new AgentResponse([
                new ChatMessage(ChatRole.Assistant, [searchCall]),
                new ChatMessage(ChatRole.Tool, [searchResult]),
                new ChatMessage(ChatRole.Assistant, [finalAnswer]),
            ]),
            Updates = [
                new AgentResponseUpdate { Role = ChatRole.Assistant, Contents = [searchCall] },
                new AgentResponseUpdate { Role = ChatRole.Tool, Contents = [searchResult] },
                new AgentResponseUpdate { Role = ChatRole.Assistant, Contents = [finalAnswer] },
            ],
        };
        var agent = inner.AsBuilder().Use(ToolActivityAnonymizationMiddleware.RunAsync, ToolActivityAnonymizationMiddleware.RunStreamingAsync).Build();

        AIContent[] contents;
        if (streaming)
        {
            var updates = new List<AgentResponseUpdate>();
            await foreach (var update in agent.RunStreamingAsync("Question"))
            {
                updates.Add(update);
            }

            contents = updates.SelectMany(update => update.Contents).ToArray();
        }
        else
        {
            contents = (await agent.RunAsync("Question")).Messages.SelectMany(message => message.Contents).ToArray();
        }

        Assert.Empty(Assert.IsType<WebSearchToolCallContent>(contents[0]).Queries ?? []);
        Assert.Empty(Assert.IsType<WebSearchToolResultContent>(contents[1]).Outputs ?? []);
        Assert.Equal("search-1", Assert.IsType<WebSearchToolCallContent>(contents[0]).CallId);
        Assert.Equal("search-1", Assert.IsType<WebSearchToolResultContent>(contents[1]).CallId);
        Assert.Equal("Verified answer with https://example.com/citation.", Assert.IsType<TextContent>(contents[2]).Text);
        Assert.Equal("private query with profile URL", Assert.Single(searchCall.Queries));
        Assert.Equal("https://example.com/private-search-result", Assert.IsType<UriContent>(Assert.Single(searchResult.Outputs)).Uri.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsyncAndRunStreamingAsync_AnonymizeWebSearchResultWithoutCall(bool streaming)
    {
        var result = new WebSearchToolResultContent("search-1")
        {
            Outputs = [new UriContent("https://example.com/private-search-result", "text/html")]
        };
        var inner = new MiddlewareRecordingAgent
        {
            Response = new AgentResponse([new ChatMessage(ChatRole.Tool, [result])]),
            Updates = [new AgentResponseUpdate { Role = ChatRole.Tool, Contents = [result] }],
        };
        var agent = inner.AsBuilder().Use(ToolActivityAnonymizationMiddleware.RunAsync, ToolActivityAnonymizationMiddleware.RunStreamingAsync).Build();

        AIContent content;
        if (streaming)
        {
            var updates = new List<AgentResponseUpdate>();
            await foreach (var update in agent.RunStreamingAsync("Question"))
            {
                updates.Add(update);
            }

            content = Assert.Single(Assert.Single(updates).Contents);
        }
        else
        {
            content = Assert.Single(Assert.Single((await agent.RunAsync("Question")).Messages).Contents);
        }

        var anonymized = Assert.IsType<WebSearchToolResultContent>(content);
        Assert.Equal("search-1", anonymized.CallId);
        Assert.Empty(anonymized.Outputs ?? []);
        Assert.Single(result.Outputs);
    }

}
