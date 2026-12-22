using System.Net;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class AskCommandHandlerTests
{
    [Fact]
    public async Task RunAsync_Remote_LogsAnswerAndConversationId()
    {
        var options = Options.Create(new A2AClientOptions { Endpoint = "https://remote.example/api/a2a", Credential = new() { Type = "None" } });
        using var services = new ServiceCollection()
            .AddSingleton<IOptions<A2AClientOptions>>(options)
            .AddSingleton(new A2AClient(new HttpClient(new A2AResponseHandler()), options))
            .BuildServiceProvider();
        var logger = new RecordingLogger();
        var handler = new AskCommandHandler(services, logger);

        await handler.RunAsync("Hello", conversationId: null, remote: true, peerName: null, CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("Remote answer", entry.Properties["Answer"]);
        Assert.Equal("conversation-1", entry.Properties["ConversationId"]);
    }

    private sealed class A2AResponseHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"message":{"contextId":"conversation-1","parts":[{"kind":"text","text":"Remote answer"}]}}"""),
            });
    }

    private sealed class RecordingLogger : ILogger<AskCommandHandler>
    {
        public List<(LogLevel Level, Dictionary<string, object?> Properties)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var properties = (IReadOnlyList<KeyValuePair<string, object?>>)state!;
            Entries.Add((logLevel, properties.ToDictionary(pair => pair.Key, pair => pair.Value)));
        }
    }
}
