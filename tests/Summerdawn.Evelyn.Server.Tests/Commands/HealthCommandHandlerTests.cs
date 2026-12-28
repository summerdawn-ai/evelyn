using System.ClientModel.Primitives;
using System.Net;
using System.Text;
using System.Text.Json;

using Azure.Identity;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Client;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class HealthCommandHandlerTests
{
    [Fact]
    public async Task CheckConnectorAsync_MicrosoftAuthenticationFailure_ReturnsFailureAndLogsReason()
    {
        using var fixture = CreateFixture(includeMicrosoftSettings: true);

        int exitCode = await fixture.Handler.CheckConnectorAsync("Microsoft", CancellationToken.None);

        Assert.Equal(1, exitCode);
        var error = Assert.Single(fixture.LoggerProvider.Messages, log => log.Level == LogLevel.Error);
        Assert.Equal("Health check for connector Microsoft failed. Invalid client secret.", error.Message);
        Assert.Null(error.Exception);
        Assert.Contains(fixture.LoggerProvider.Messages, log => log.Level == LogLevel.Debug && log.Exception is AuthenticationFailedException);
    }

    [Fact]
    public async Task CheckAllAsync_MicrosoftAuthenticationFailure_ReturnsFailureAndLogsReason()
    {
        using var fixture = CreateFixture(includeMicrosoftSettings: true);

        int exitCode = await fixture.Handler.CheckAllAsync(CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "Health check for connector Microsoft failed. Invalid client secret.",
            Assert.Single(fixture.LoggerProvider.Messages, log => log.Level == LogLevel.Error).Message);
    }

    [Fact]
    public async Task CheckAllAsync_WithoutSourceConnectors_ReturnsFailureAndWarnsForOptionalConnectors()
    {
        var services = CreateServices();
        using var provider = services.BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = CreateHandler(provider, loggerFactory);

        int exitCode = await handler.CheckAllAsync(CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Equal(2, loggerProvider.Messages.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("is not configured.")));
        Assert.Contains(loggerProvider.Messages, entry => entry.Level == LogLevel.Error && entry.Message == "No source connectors are configured.");
    }

    [Fact]
    public async Task CheckAllAsync_AgentReferencesMissingProvider_ReportsAgentFailure()
    {
        var agents = new AgentFactoryOptions
        {
            Providers = { ["Available"] = TestProvider() },
            Types = { [AgentType.Federation] = new() { Provider = "Missing", Model = "test" } }
        };
        using var fixture = CreateAgentFixture(agents, new RecordingHealthHandler());

        int exitCode = await fixture.Handler.CheckAllAsync(CancellationToken.None);

        Assert.Equal(1, exitCode);
        var error = Assert.Single(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Error);
        Assert.Contains("Federation", error.Message);
        Assert.Contains("Missing", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CheckAsync_FederationUsesChatGpt_FailsBeforeSignIn(bool aggregate)
    {
        var agents = new AgentFactoryOptions
        {
            Providers =
            {
                ["Default"] = new ResponsesProviderDefinition { BaseUrl = "https://api.openai.com/v1/responses", Credential = { Type = "ChatGptLoginCredential" } }
            },
            Types = { [AgentType.Federation] = new() { Provider = "default", Model = "test" } }
        };
        using var fixture = CreateAgentFixture(agents, new RecordingHealthHandler());

        int exitCode = aggregate
            ? await fixture.Handler.CheckAllAsync(CancellationToken.None)
            : await fixture.Handler.CheckProviderAsync("Default", CancellationToken.None);

        Assert.Equal(1, exitCode);
        var error = Assert.Single(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Error);
        Assert.Contains("Federation", error.Message);
        Assert.Contains("Sign in with ChatGPT", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CheckAsync_UnassignedProvider_WarnsWithoutProbingOrFailing(bool aggregate)
    {
        var agents = new AgentFactoryOptions { Providers = { ["Unused"] = TestProvider() } };
        var requests = new RecordingHealthHandler();
        using var fixture = CreateAgentFixture(agents, requests);

        int exitCode = aggregate
            ? await fixture.Handler.CheckAllAsync(CancellationToken.None)
            : await fixture.Handler.CheckProviderAsync("Unused", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Empty(requests.Models);
        Assert.Single(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Unused"));
        Assert.DoesNotContain(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Information && entry.Message.Contains("Unused"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CheckAsync_FirstModelFails_StillProbesEachAgentOnce(bool aggregate)
    {
        var agents = new AgentFactoryOptions
        {
            Providers = { ["Shared"] = TestProvider() },
            Types =
            {
                [AgentType.Pipeline] = new() { Provider = "Shared", Model = "broken" },
                [AgentType.Assistant] = new() { Provider = "shared", Model = "working" }
            }
        };
        var requests = new RecordingHealthHandler();
        using var fixture = CreateAgentFixture(agents, requests);

        int exitCode = aggregate
            ? await fixture.Handler.CheckAllAsync(CancellationToken.None)
            : await fixture.Handler.CheckProviderAsync("Shared", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Equal(["broken", "working"], requests.Models);
        Assert.Contains(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Error && entry.Message.Contains("Pipeline"));
        Assert.Contains(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Information && entry.Message.Contains("Assistant"));
    }

    [Fact]
    public async Task CheckProviderAsync_UnknownProvider_ReturnsFailure()
    {
        using var fixture = CreateFixture();

        int exitCode = await fixture.Handler.CheckProviderAsync("Missing", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains(fixture.LoggerProvider.Messages, entry => entry.Level == LogLevel.Error && entry.Message.Contains("Missing"));
    }

    [Fact]
    public async Task CheckConnectorAsync_WithNoMicrosoftMailbox_LogsUnhealthyWithoutThrowing()
    {
        var services = CreateServices(microsoft: new MicrosoftConnectorOptions());
        using var provider = services.BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = CreateHandler(provider, loggerFactory);

        int exitCode = await handler.CheckConnectorAsync("Microsoft", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Equal(
            "Health check for connector Microsoft failed. The Microsoft connector is missing its user ID.",
            Assert.Single(loggerProvider.Messages, log => log.Level == LogLevel.Error).Message);
    }

    [Fact]
    public async Task CheckMcpServerAsync_DiscoversConfiguredToolsWithoutInvokingThem()
    {
        var server = new McpServerDefinition { Tools = ["profile"] };
        var registry = new RecordingMcpToolRegistry(["profile"]);
        var agents = new AgentFactoryOptions
        {
            McpServers = new Dictionary<string, McpServerDefinition> { ["profile-server"] = server },
        };
        using var services = CreateServices(agents: agents).AddSingleton<IMcpToolRegistry>(registry).BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loggerProvider));
        var handler = CreateHandler(services, loggerFactory);

        int exitCode = await handler.CheckMcpServerAsync("profile-server", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.True(registry.DiscoveryRequested);
        Assert.Equal(0, registry.ToolRequests);
    }

    private static ChatProviderDefinition TestProvider() => new() { BaseUrl = "https://model.example.test/v1", Credential = new() { ApiKey = "test" } };

    private static HealthCheckFixture CreateAgentFixture(AgentFactoryOptions agents, RecordingHealthHandler requests)
    {
        var services = CreateServices(new MicrosoftConnectorOptions { UserId = "user@example.test" }, agents);
        services.AddHttpClient().ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => requests));
        services.AddSingleton<Func<string, AuthenticationPolicy>>((string _) => throw new NotSupportedException("These providers use API keys."));
        services.AddSingleton<ChatClientFactory>();
        services.AddSingleton(new MicrosoftGraphPageClient(new HttpClient(requests), NullLogger<MicrosoftGraphPageClient>.Instance));
        return CreateFixture(services);
    }

    private static HealthCheckFixture CreateFixture(bool includeMicrosoftSettings = true)
    {
        var services = CreateServices(microsoft: new MicrosoftConnectorOptions { UserId = includeMicrosoftSettings ? "user@example.com" : null })
            .AddSingleton(new MicrosoftGraphPageClient(
                new HttpClient(new ThrowingHttpMessageHandler(new AuthenticationFailedException("Invalid client secret."))),
                NullLogger<MicrosoftGraphPageClient>.Instance));
        return CreateFixture(services);
    }

    private static HealthCheckFixture CreateFixture(IServiceCollection services)
    {
        var provider = services.BuildServiceProvider();
        var loggerProvider = new RecordingLoggerProvider();
        var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(loggerProvider));
        var handler = CreateHandler(provider, loggerFactory);
        return new HealthCheckFixture(handler, provider, loggerProvider, loggerFactory);
    }

    private static ServiceCollection CreateServices(MicrosoftConnectorOptions? microsoft = null, AgentFactoryOptions? agents = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOptions<AgentFactoryOptions>>(Options.Create(agents ?? new AgentFactoryOptions()));
        services.AddSingleton<IOptions<MicrosoftConnectorOptions>>(Options.Create(microsoft ?? new MicrosoftConnectorOptions()));
        services.AddSingleton<IOptions<LinkedInConnectorOptions>>(Options.Create(new LinkedInConnectorOptions()));
        return services;
    }

    private static HealthCommandHandler CreateHandler(ServiceProvider services, ILoggerFactory loggerFactory) =>
        new(services, services.GetRequiredService<IOptions<AgentFactoryOptions>>(),
            services.GetRequiredService<IOptions<MicrosoftConnectorOptions>>(),
            services.GetRequiredService<IOptions<LinkedInConnectorOptions>>(),
            loggerFactory.CreateLogger<HealthCommandHandler>());

    private sealed class HealthCheckFixture : IDisposable
    {
        private readonly ServiceProvider services;
        private readonly ILoggerFactory loggerFactory;

        internal HealthCheckFixture(HealthCommandHandler handler, ServiceProvider services, RecordingLoggerProvider loggerProvider,
            ILoggerFactory loggerFactory)
        {
            Handler = handler;
            this.services = services;
            LoggerProvider = loggerProvider;
            this.loggerFactory = loggerFactory;
        }

        internal HealthCommandHandler Handler { get; }
        internal RecordingLoggerProvider LoggerProvider { get; }

        public void Dispose()
        {
            loggerFactory.Dispose();
            services.Dispose();
        }
    }

    private sealed class RecordingHealthHandler : HttpMessageHandler
    {
        internal List<string> Models { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // A successful contacts page keeps the aggregate exit code independent of connector configuration.
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage { Content = new StringContent("""{"value":[]}""") };
            }

            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            string model = body.RootElement.GetProperty("model").GetString()!;
            Models.Add(model);
            return model == "broken" ? new HttpResponseMessage(HttpStatusCode.BadRequest) : new HttpResponseMessage
            {
                Content = new StringContent("""
                    {"id":"chat_test","object":"chat.completion","created":1,"model":"working",
                     "choices":[{"index":0,"message":{"role":"assistant","content":"OK"},"finish_reason":"stop"}]}
                    """, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class ThrowingHttpMessageHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class RecordingMcpToolRegistry(IReadOnlyCollection<string> toolNames) : IMcpToolRegistry
    {
        internal bool DiscoveryRequested { get; private set; }
        internal int ToolRequests { get; private set; }

        public Task<McpClientTool> GetToolAsync(McpServerDefinition server, string toolName, CancellationToken cancellationToken = default)
        {
            ToolRequests++;
            throw new NotSupportedException("Health checks must not invoke MCP tools.");
        }

        public Task<IReadOnlyCollection<string>> GetToolNamesAsync(McpServerDefinition server, CancellationToken cancellationToken = default)
        {
            DiscoveryRequested = true;
            return Task.FromResult(toolNames);
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        internal List<(LogLevel Level, string Message, Exception? Exception)> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(RecordingLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => provider.Messages.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
