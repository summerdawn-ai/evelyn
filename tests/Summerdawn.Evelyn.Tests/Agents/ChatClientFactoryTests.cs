using System.ClientModel;
using System.Net;
using System.Text;

using Microsoft.Extensions.AI;

using Polly.CircuitBreaker;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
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
                options.Retry.DelayGenerator = RetryAfterDelayGenerator.GenerateAsync;
                options.Retry.MaxRetryAttempts = 1;
                options.CircuitBreaker.MinimumThroughput = 2;
                options.CircuitBreaker.FailureRatio = 0.5;
            });
        services.AddHttpClient("agents-second").ConfigurePrimaryHttpMessageHandler(() => healthyHandler)
            .AddStandardResilienceHandler(options => options.Retry.DelayGenerator = RetryAfterDelayGenerator.GenerateAsync);
        using var provider = services.BuildServiceProvider();
        using var factory = new ChatClientFactory(Options.Create(new AgentOptions
        {
            Types = new Dictionary<AgentType, AgentTypeConfig>
            {
                [AgentType.Pipeline] = new() { Provider = "first", Model = "test-model" },
                [AgentType.Interactive] = new() { Provider = "second", Model = "test-model" },
            },
            Providers = new Dictionary<string, AgentProviderOptions>
            {
                ["first"] = new() { Type = AgentProviderType.Responses, BaseUrl = "https://example.invalid", ApiKey = "test-key" },
                ["second"] = new() { Type = AgentProviderType.Responses, BaseUrl = "https://example.invalid", ApiKey = "test-key" },
            },
        }), provider.GetRequiredService<IHttpClientFactory>(), NullLoggerFactory.Instance);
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
                options.Retry.DelayGenerator = RetryAfterDelayGenerator.GenerateAsync;
            });
        using var provider = services.BuildServiceProvider();
        using var factory = new ChatClientFactory(Options.Create(new AgentOptions
        {
            Types = new Dictionary<AgentType, AgentTypeConfig> { [AgentType.Pipeline] = new() { Provider = "test", Model = "test-model" } },
            Providers = new Dictionary<string, AgentProviderOptions> { ["test"] = new() { Type = type, BaseUrl = "https://example.invalid", ApiKey = "test-key" } },
        }), provider.GetRequiredService<IHttpClientFactory>(), NullLoggerFactory.Instance);
        using var client = factory.CreateChatClient(AgentType.Pipeline, "test-model");

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Synthetic question")]);
        Assert.Equal("OK", response.Text);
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
            ["Evelyn:Agents:Providers:test:ApiKey"] = "test-key",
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
    }

    private sealed class ModelHandler(AgentProviderType type) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool AlwaysRateLimited { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var response = new HttpResponseMessage(Calls == 1 || AlwaysRateLimited ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
            response.Headers.TryAddWithoutValidation("x-ms-retry-after-ms", "0");
            string json = response.StatusCode == HttpStatusCode.TooManyRequests
                ? """{"error":{"code":"rate_limit_exceeded","message":"Synthetic quota failure"}}"""
                : type == AgentProviderType.Chat
                    ? """{"id":"chat_test","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"OK"},"finish_reason":"stop"}]}"""
                    : """{"id":"resp_test","object":"response","created_at":1,"status":"completed","model":"test-model","output":[{"id":"msg_test","type":"message","role":"assistant","status":"completed","content":[{"type":"output_text","text":"OK","annotations":[]}]}]}""";
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }
}
