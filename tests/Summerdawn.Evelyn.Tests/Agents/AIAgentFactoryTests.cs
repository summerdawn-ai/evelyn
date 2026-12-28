using System.Net;
using System.Text;
using System.Text.Json.Nodes;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class AIAgentFactoryTests
{
    [Fact]
    public void AgentConfigs_ReferenceRegisteredTools()
    {
        foreach (var config in AIAgentFactory.AgentConfigs.Values)
        {
            Assert.All(config.Tools, tool => Assert.True(AIAgentFactory.Tools.ContainsKey(tool), $"Tool '{tool}' of agent '{config.Key}' is not registered."));
        }
    }

    [Fact]
    public async Task CreateAsync_TypeDoesNotAllowMcpTool_SkipsDiscovery()
    {
        using var handler = new McpHandler { Available = true };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_a", []));

        var agent = await factory.CreateAsync(AgentKeys.ContactEnrichment, services);

        Assert.NotNull(agent);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task CreateAsync_McpToolSelection_IsCaseSensitive()
    {
        using var handler = new McpHandler { Available = true };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_a", ["TOOL_A"]));

        var agent = await factory.CreateAsync(AgentKeys.ContactEnrichment, services);

        Assert.NotNull(agent);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task CreateAsync_UsesMcpToolsSelectedWhenFactoryWasConstructed()
    {
        using var handler = new McpHandler { Available = true };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var options = CreateOptions("tool_a");
        var factory = new AIAgentFactory(clientFactory, registry, options);
        options.Value.Types[AgentType.Pipeline].AllowedTools = [];

        var agent = await factory.CreateAsync(AgentKeys.ContactEnrichment, services);

        Assert.NotNull(agent);
        Assert.True(handler.Requests > 0);
    }

    [Fact]
    public async Task CreateAsync_AgentDoesNotAllowMcpTools_SkipsDiscovery()
    {
        using var handler = new McpHandler { Available = true };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_a"));

        var agent = await factory.CreateAsync(AgentKeys.PrivacyFilter, services);

        Assert.NotNull(agent);
        Assert.Equal(0, handler.Requests);
    }

    [Theory]
    [InlineData("unknown_tool")]
    [InlineData("WEB_SEARCH")]
    public async Task CreateAsync_UnsupportedProviderTool_FailsWhenFactoryIsConstructed(string toolName)
    {
        using var handler = new McpHandler();
        using var services = CreateServices(handler);
        var options = CreateOptions("tool_a");
        options.Value.Providers["test"] = new ResponsesProviderDefinition
        {
            BaseUrl = "https://model.invalid",
            Credential = new() { ApiKey = "test-key" },
            Tools = [toolName],
        };
        using var clientFactory = new ChatClientFactory(services.GetRequiredService<IHttpClientFactory>(), null, NullLoggerFactory.Instance, options);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);

        var error = Assert.Throws<InvalidOperationException>(() => new AIAgentFactory(clientFactory, registry, options));

        Assert.Contains(toolName, error.Message, StringComparison.Ordinal);
        Assert.Contains("Provider 'test'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_DuplicateMcpAndProviderTool_FailsBeforeCreatingChatClient()
    {
        using var handler = new McpHandler { Available = true, ToolName = "web_search" };
        await using var services = CreateServices(handler);
        var options = CreateOptions("web_search");
        options.Value.Providers["test"] = new ResponsesProviderDefinition
        {
            BaseUrl = "https://model.invalid",
            Credential = new() { ApiKey = "test-key" },
            Tools = ["web_search"],
        };
        options.Value.Types[AgentType.Pipeline].Model = string.Empty;
        using var clientFactory = new ChatClientFactory(services.GetRequiredService<IHttpClientFactory>(), null, NullLoggerFactory.Instance, options);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, options);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services));

        Assert.Equal("Agent 'contact-enrichment' has more than one tool named 'web_search'.", error.Message);
        Assert.Equal(1, handler.Discoveries);
    }

    [Fact]
    public async Task CreateAsync_MissingConfiguredToolFailsClearlyAndDoesNotRepeatSuccessfulDiscovery()
    {
        using var handler = new McpHandler { Available = true };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_b"));

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services));
            Assert.Contains("tool_b", error.Message);
            Assert.Contains("does not expose", error.Message);
        }

        Assert.Equal(1, handler.Discoveries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_RetriesFailedDiscoveryAndReusesSuccessfulDiscoveryDuringOutage(bool cancelDiscovery)
    {
        using var handler = new McpHandler { CancelDiscovery = cancelDiscovery };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_a"));

        await Assert.ThrowsAnyAsync<Exception>(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services));
        Assert.True(handler.Requests > 0);
        Assert.Equal(0, handler.Discoveries);

        handler.Available = true;
        var recovered = await factory.CreateAsync(AgentKeys.ContactEnrichment, services);
        Assert.NotNull(recovered);
        Assert.Equal(1, handler.Discoveries);
        int requestsAfterRecovery = handler.Requests;

        handler.Available = false;
        var cached = await factory.CreateAsync(AgentKeys.ContactEnrichment, services);
        Assert.NotNull(cached);
        Assert.Equal(requestsAfterRecovery, handler.Requests);
        Assert.Equal(1, handler.Discoveries);
    }

    [Fact]
    public async Task CreateAsync_CanceledCallerDoesNotCancelSharedDiscovery()
    {
        using var handler = new McpHandler { Available = true, DiscoveryGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var services = CreateServices(handler);
        using var clientFactory = CreateClientFactory(services);
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(), NullLogger<McpToolRegistry>.Instance);
        var factory = new AIAgentFactory(clientFactory, registry, CreateOptions("tool_a"));
        using var cancellation = new CancellationTokenSource();

        var canceled = factory.CreateAsync(AgentKeys.ContactEnrichment, services, cancellation.Token);
        await handler.RequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var surviving = factory.CreateAsync(AgentKeys.ContactEnrichment, services);
        try
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            handler.DiscoveryGate.SetResult();
        }

        Assert.NotNull(await surviving.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, handler.Discoveries);
    }

    private static ServiceProvider CreateServices(McpHandler handler)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient("mcp").ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddHttpClient("agents-test");
        return services.BuildServiceProvider();
    }

    private static ChatClientFactory CreateClientFactory(IServiceProvider services) =>
        new(services.GetRequiredService<IHttpClientFactory>(), null, NullLoggerFactory.Instance, CreateOptions("tool_a"));

    private static IOptions<AgentFactoryOptions> CreateOptions(string toolName, string[]? allowedTools = null) => Options.Create(new AgentFactoryOptions
    {
        Types = new Dictionary<AgentType, AgentTypeDefinition>
        {
            [AgentType.Pipeline] = new() { Provider = "test", Model = "test-model", AllowedTools = allowedTools ?? [toolName] },
            [AgentType.Assistant] = new() { Provider = "test", Model = "test-model", AllowedTools = allowedTools ?? [toolName] },
        },
        Providers = new Dictionary<string, IAgentProviderDefinition>
        {
            ["test"] = new ChatProviderDefinition { BaseUrl = "https://model.invalid", Credential = new() { ApiKey = "test-key" } },
        },
        McpServers = new Dictionary<string, McpServerDefinition>
        {
            ["test"] = new() { Url = "https://mcp.invalid/mcp", Tools = [toolName] },
        },
    });

    private sealed class McpHandler : HttpMessageHandler
    {
        public string ToolName { get; set; } = "tool_a";
        public bool Available { get; set; }
        public bool CancelDiscovery { get; set; }
        public TaskCompletionSource? DiscoveryGate { get; set; }
        public TaskCompletionSource RequestStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Discoveries { get; private set; }
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            RequestStarted.TrySetResult();
            if (DiscoveryGate is not null)
            {
                await DiscoveryGate.Task.WaitAsync(cancellationToken);
            }

            if (!Available)
            {
                if (CancelDiscovery)
                {
                    throw new OperationCanceledException("Simulated MCP discovery cancellation.");
                }

                throw new HttpRequestException("Simulated MCP endpoint unavailable.");
            }

            if (request.Method != HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            }

            var message = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            string method = message["method"]!.GetValue<string>();
            if (message["id"] is null)
            {
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }

            if (method == "server/discover")
            {
                // Model an initialize-capable server so the SDK negotiates its supported fallback.
                var unsupported = new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = message["id"]!.DeepClone(),
                    ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
                };
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(unsupported.ToJsonString(), Encoding.UTF8, "application/json"),
                };
            }

            JsonNode result;
            if (method == "initialize")
            {
                result = new JsonObject
                {
                    ["protocolVersion"] = message["params"]!["protocolVersion"]!.DeepClone(),
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "test-server", ["version"] = "1.0" },
                };
            }
            else if (method == "tools/list")
            {
                Discoveries++;
                result = JsonNode.Parse("""
                    {"tools":[{"name":"tool_a","description":"Look up public contact information.","inputSchema":{"type":"object","properties":{}}}]}
                    """)!;
                result["tools"]![0]!["name"] = ToolName;
            }
            else
            {
                throw new InvalidOperationException($"Unexpected test MCP method '{method}'.");
            }

            var response = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone(), ["result"] = result };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response.ToJsonString(), Encoding.UTF8, "application/json"),
            };
        }
    }
}
