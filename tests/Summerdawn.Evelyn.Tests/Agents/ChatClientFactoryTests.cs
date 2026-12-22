using System.ClientModel;
using System.Diagnostics;
using System.Net;
using System.Text;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Polly.CircuitBreaker;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ChatClientFactoryTests
{
    [Fact]
    public async Task CreateChatClient_SameHostProvidersHaveIndependentResilience()
    {
        using var failingHandler = new ModelHandler(AgentProviderType.Responses) { AlwaysRateLimited = true };
        using var healthyHandler = new ModelHandler(AgentProviderType.Responses);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient("agents-first").ConfigurePrimaryHttpMessageHandler(() => failingHandler)
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.ShouldRetryAfterHeader = false;
                options.Retry.Delay = TimeSpan.FromMilliseconds(1);
                options.Retry.MaxRetryAttempts = 1;
                options.CircuitBreaker.MinimumThroughput = 2;
                options.CircuitBreaker.FailureRatio = 0.5;
            });
        services.AddHttpClient("agents-second").ConfigurePrimaryHttpMessageHandler(() => healthyHandler)
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.ShouldRetryAfterHeader = false;
                options.Retry.Delay = TimeSpan.FromMilliseconds(1);
            });
        using var provider = services.BuildServiceProvider();
        using var factory = new ChatClientFactory(provider.GetRequiredService<IHttpClientFactory>(), NullLoggerFactory.Instance, Options.Create(new AgentFactoryOptions
        {
            Types = new Dictionary<AgentType, AgentTypeDefinition>
            {
                [AgentType.Pipeline] = new() { Provider = "first", Model = "test-model" },
                [AgentType.Interactive] = new() { Provider = "second", Model = "test-model" },
            },
            Providers = new Dictionary<string, IAgentProviderDefinition>
            {
                ["first"] = new ResponsesProviderDefinition { BaseUrl = "https://example.invalid", Credential = new() { ApiKey = "test-key" } },
                ["second"] = new ResponsesProviderDefinition { BaseUrl = "https://example.invalid", Credential = new() { ApiKey = "test-key" } },
            },
        }));
        using var first = factory.CreateChatClient(AgentType.Pipeline, "test-model");
        using var second = factory.CreateChatClient(AgentType.Interactive, "test-model");
        ChatMessage[] messages = [new(ChatRole.User, "Synthetic question")];

        await Assert.ThrowsAsync<ClientResultException>(() => first.GetResponseAsync(messages));
        await Assert.ThrowsAnyAsync<BrokenCircuitException>(() => first.GetResponseAsync(messages));
        var response = await second.GetResponseAsync(messages);

        Assert.Equal("OK", response.Text);
        Assert.Equal(2, failingHandler.Calls);
        Assert.Equal(2, healthyHandler.Calls);
    }

    [Theory]
    [InlineData(AgentProviderType.Chat)]
    [InlineData(AgentProviderType.Responses)]
    public async Task CreateChatClient_UsesFactoryResilienceWithoutSdkRetries(AgentProviderType type)
    {
        using var handler = new ModelHandler(type);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient("agents-test").ConfigurePrimaryHttpMessageHandler(() => handler)
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.ShouldRetryAfterHeader = false;
                options.Retry.Delay = TimeSpan.FromMilliseconds(1);
            });
        using var provider = services.BuildServiceProvider();
        using var factory = new ChatClientFactory(provider.GetRequiredService<IHttpClientFactory>(), NullLoggerFactory.Instance, Options.Create(new AgentFactoryOptions
        {
            Types = new Dictionary<AgentType, AgentTypeDefinition> { [AgentType.Pipeline] = new() { Provider = "test", Model = "test-model" } },
            Providers = new Dictionary<string, IAgentProviderDefinition>
            {
                ["test"] = type == AgentProviderType.Chat
                    ? new ChatProviderDefinition { BaseUrl = "https://example.invalid", Credential = new() { Type = "None" } }
                    : new ResponsesProviderDefinition { BaseUrl = "https://example.invalid", Credential = new() { Type = "None" } },
            },
        }));
        using var client = factory.CreateChatClient(AgentType.Pipeline, "test-model");

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Synthetic question")]);
        Assert.Equal("OK", response.Text);
        Assert.False(handler.SentAuthorization);
        Assert.Equal(2, handler.Calls);

        handler.AlwaysRateLimited = true;
        var exception = await Assert.ThrowsAsync<ClientResultException>(() => client.GetResponseAsync([new ChatMessage(ChatRole.User, "Synthetic question")]));
        Assert.Equal(429, exception.Status);
        Assert.Equal(4, handler.Calls);
    }

    [Theory]
    [InlineData(AgentProviderType.Chat)]
    [InlineData(AgentProviderType.Responses)]
    public async Task CreateChatClient_ProductionPolicyRetriesWithoutOpeningCircuit(AgentProviderType type)
    {
        using var handler = new ModelHandler(type) { AlwaysRateLimited = true };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Agents:Types:Pipeline:Provider"] = "test",
            ["Evelyn:Agents:Types:Pipeline:Model"] = "test-model",
            ["Evelyn:Agents:Providers:test:Type"] = type.ToString(),
            ["Evelyn:Agents:Providers:test:BaseUrl"] = "https://example.invalid",
            ["Evelyn:Agents:Providers:test:Credential:ApiKey"] = "test-key",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        var timeProvider = new FastRetryTimeProvider();
        services.AddSingleton<TimeProvider>(timeProvider);
        services.AddEvelynServices(configuration);
        services.AddHttpClient("agents-test").ConfigurePrimaryHttpMessageHandler(() => handler);
        using var provider = services.BuildServiceProvider();
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient("agents-test");
        Assert.Equal(Timeout.InfiniteTimeSpan, httpClient.Timeout);
        using var client = provider.GetRequiredService<ChatClientFactory>().CreateChatClient(AgentType.Pipeline, "test-model");
        ChatMessage[] messages = [new(ChatRole.User, "Synthetic question")];

        // Exceed the standard breaker's 100-attempt minimum throughput within its sampling window.
        for (int request = 0; request < 6; request++)
        {
            var exception = await Assert.ThrowsAsync<ClientResultException>(() => client.GetResponseAsync(messages));
            Assert.Equal(429, exception.Status);
            Assert.Equal((request + 1) * 21, handler.Calls);
        }

        handler.AlwaysRateLimited = false;
        var response = await client.GetResponseAsync(messages);

        Assert.Equal("OK", response.Text);
        Assert.Equal(127, handler.Calls);
        Assert.Equal(120, timeProvider.RetryTimerCount);
    }

    [Theory]
    [InlineData(AgentProviderType.Chat, "Retry-After", "0")]
    [InlineData(AgentProviderType.Chat, "Retry-After", "300")]
    [InlineData(AgentProviderType.Chat, "retry-after-ms", "150")]
    [InlineData(AgentProviderType.Responses, "Retry-After", "0")]
    [InlineData(AgentProviderType.Responses, "Retry-After", "300")]
    [InlineData(AgentProviderType.Responses, "x-ms-retry-after-ms", "150")]
    public async Task CreateChatClient_ProductionPolicyIgnoresRetryHeadersAndBacksOff(AgentProviderType type, string retryHeader, string retryValue)
    {
        using var handler = new ModelHandler(type) { RateLimitedCalls = 3, RetryHeader = retryHeader, RetryValue = retryValue };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Agents:Types:Pipeline:Provider"] = "test",
            ["Evelyn:Agents:Types:Pipeline:Model"] = "test-model",
            ["Evelyn:Agents:Providers:test:Type"] = type.ToString(),
            ["Evelyn:Agents:Providers:test:BaseUrl"] = "https://example.invalid",
            ["Evelyn:Agents:Providers:test:Credential:ApiKey"] = "test-key",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);
        services.AddHttpClient("agents-test").ConfigurePrimaryHttpMessageHandler(() => handler);
        using var provider = services.BuildServiceProvider();
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient("agents-test");
        Assert.Equal(Timeout.InfiniteTimeSpan, httpClient.Timeout);
        using var client = provider.GetRequiredService<ChatClientFactory>().CreateChatClient(AgentType.Pipeline, "test-model");
        ChatMessage[] messages = [new(ChatRole.User, "Synthetic question")];
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        var stopwatch = Stopwatch.StartNew();
        var response = await client.GetResponseAsync(messages, cancellationToken: cancellation.Token);

        Assert.Equal("OK", response.Text);
        Assert.Equal(4, handler.Calls);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(5), $"Three retries took only {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task CreateChatClient_ForAssistantAgent_RespondsWhilePipelineRequestsAreBlocked()
    {
        using var handler = new StarvationHandler();
        using var appConnection = new SqliteConnection("Data Source=:memory:");
        using var derivedConnection = new SqliteConnection("Data Source=:memory:");
        await appConnection.OpenAsync();
        await derivedConnection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContextFactory<EvelynAppDbContext>(options => options.UseSqlite(appConnection));
        services.AddDbContextFactory<EvelynDerivedDbContext>(options => options.UseSqlite(derivedConnection));
        services.Configure<A2AClientOptions>(_ => { });
        services.AddHttpClient<A2AClient>();
        services.AddHttpClient("agents-test").ConfigurePrimaryHttpMessageHandler(() => handler);
        using var serviceProvider = services.BuildServiceProvider();

        await using (var appDb = await serviceProvider.GetRequiredService<IDbContextFactory<EvelynAppDbContext>>().CreateDbContextAsync())
        {
            await appDb.Database.EnsureCreatedAsync();
        }

        var agentOptions = Options.Create(new AgentFactoryOptions
        {
            Types = new Dictionary<AgentType, AgentTypeDefinition>
            {
                [AgentType.Interactive] = new() { Provider = "test", Model = "test-model" },
                [AgentType.Pipeline] = new() { Provider = "test", Model = "test-model" },
            },
            Providers = new Dictionary<string, IAgentProviderDefinition>
            {
                ["test"] = new ChatProviderDefinition
                {
                    BaseUrl = "https://example.invalid",
                    Credential = new() { ApiKey = "test-key" },
                },
            },
        });
        using var chatClientFactory = new ChatClientFactory(serviceProvider.GetRequiredService<IHttpClientFactory>(),
            serviceProvider.GetRequiredService<ILoggerFactory>(), agentOptions);
        await using var registry = new McpToolRegistry(serviceProvider.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var agentFactory = new AIAgentFactory(chatClientFactory, registry, agentOptions);
        var pipelineAgent = await agentFactory.CreateAsync("contact-enrichment", serviceProvider);
        var assistantAgent = await agentFactory.CreateAsync(AgentKeys.Assistant, serviceProvider);
        using var pipelineCancellation = new CancellationTokenSource();
        var pipelineCalls = Enumerable.Range(0, 2)
            .Select(index => pipelineAgent.RunAsync($"Summarize contact {index}.", cancellationToken: pipelineCancellation.Token))
            .ToArray();

        try
        {
            await handler.PipelineCallsStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var stopwatch = Stopwatch.StartNew();
            var assistantResponse = await assistantAgent.RunAsync("Answer this dashboard question.", cancellationToken: pipelineCancellation.Token)
                .WaitAsync(TimeSpan.FromSeconds(5));
            stopwatch.Stop();

            Assert.Equal("OK", assistantResponse.Text);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"The assistant response took {stopwatch.Elapsed}.");
            Assert.All(pipelineCalls, call => Assert.False(call.IsCompleted));
        }
        finally
        {
            handler.ReleasePipelineCalls();
            await Task.WhenAll(pipelineCalls).WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private sealed class FastRetryTimeProvider : TimeProvider
    {
        private int retryTimerCount;

        public int RetryTimerCount => retryTimerCount;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            // Timeout timers start disabled and are armed through Change; keep those unchanged.
            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                Interlocked.Increment(ref retryTimerCount);
                dueTime = TimeSpan.FromMilliseconds(1);
            }

            return new Timer(callback, state, dueTime, period);
        }
    }

    private sealed class ModelHandler(AgentProviderType type) : HttpMessageHandler
    {
        private int calls;
        public bool SentAuthorization { get; private set; }

        public int Calls => calls;
        public bool AlwaysRateLimited { get; set; }
        public int RateLimitedCalls { get; set; } = 1;
        public int RetryAfterMilliseconds { get; set; }
        public long RateLimitedUntil { get; set; }
        public string RetryHeader { get; set; } = "x-ms-retry-after-ms";
        public string? RetryValue { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SentAuthorization |= request.Headers.Authorization is not null;
            int currentCall = Interlocked.Increment(ref calls);
            bool rateLimited = currentCall <= RateLimitedCalls || AlwaysRateLimited || Stopwatch.GetTimestamp() < RateLimitedUntil;
            var response = new HttpResponseMessage(rateLimited ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
            response.Headers.TryAddWithoutValidation(RetryHeader, RetryValue ?? RetryAfterMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string json = response.StatusCode == HttpStatusCode.TooManyRequests
                ? """{"error":{"code":"rate_limit_exceeded","message":"Synthetic quota failure"}}"""
                : type == AgentProviderType.Chat
                    ? """{"id":"chat_test","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"OK"},"finish_reason":"stop"}]}"""
                    : """{"id":"resp_test","object":"response","created_at":1,"status":"completed","model":"test-model","output":[{"id":"msg_test","type":"message","role":"assistant","status":"completed","content":[{"type":"output_text","text":"OK","annotations":[]}]}]}""";
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }

    }

    private sealed class StarvationHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource<bool> releasePipelineCalls = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int calls;

        public TaskCompletionSource<bool> PipelineCallsStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ReleasePipelineCalls() => releasePipelineCalls.TrySetResult(true);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int call = Interlocked.Increment(ref calls);
            if (call <= 2)
            {
                if (call == 2)
                {
                    PipelineCallsStarted.TrySetResult(true);
                }

                await releasePipelineCalls.Task.WaitAsync(cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"id":"chat_test","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"OK"},"finish_reason":"stop"}]}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }
}
