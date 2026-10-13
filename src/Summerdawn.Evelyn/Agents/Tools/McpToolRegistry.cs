using System.Collections.Concurrent;

using ModelContextProtocol.Client;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Shares lazy HTTP MCP discovery and retains server-defined tools for the application lifetime.
/// </summary>
/// <param name="httpClientFactory">Creates the HTTP client used by the MCP transport.</param>
/// <param name="logger">Records discovery and connection failures.</param>
/// <remarks>
/// Successful discovery is reused for each endpoint until disposal. Failed discovery is removed so
/// a later request can retry, while a configured name missing from successful discovery remains a configuration error.
/// </remarks>
public sealed class McpToolRegistry(IHttpClientFactory httpClientFactory, ILogger<McpToolRegistry> logger) : IMcpToolRegistry, IDisposable, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Lazy<Task<McpEndpoint>>> endpoints = new(StringComparer.Ordinal);
    private readonly object lifetimeGate = new();
    private bool disposed;

    /// <inheritdoc />
    public async Task<McpClientTool> GetToolAsync(string endpointUrl, string toolName, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var endpointUri) || (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException($"MCP server endpoint '{endpointUrl}' must be an absolute HTTP or HTTPS URL.");
        }

        if (string.IsNullOrWhiteSpace(toolName))
        {
            throw new InvalidOperationException($"MCP server endpoint '{endpointUrl}' must configure a tool name.");
        }

        string endpointKey = endpointUri.AbsoluteUri;
        Lazy<Task<McpEndpoint>> endpointTask;
        Task<McpEndpoint> initialization;
        // Shutdown and initialization share a gate so disposal observes every started connection.
        lock (lifetimeGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            endpointTask = endpoints.GetOrAdd(endpointKey,
                _ => new Lazy<Task<McpEndpoint>>(() => ConnectAsync(endpointUri), LazyThreadSafetyMode.ExecutionAndPublication));
            // Lazy shares one discovery task across agents requesting the same endpoint.
            initialization = endpointTask.Value;
        }

        McpEndpoint endpoint;
        try
        {
            // Cancel this caller’s wait without canceling discovery shared by other agents.
            endpoint = await initialization.WaitAsync(cancellationToken);
        }
        catch when (initialization.IsFaulted || initialization.IsCanceled)
        {
            // Retry failed or canceled discovery later; cancellation of only a caller's wait leaves shared discovery intact.
            // Remove only this failed attempt; a newer retry for the endpoint must remain cached.
            endpoints.TryRemove(new KeyValuePair<string, Lazy<Task<McpEndpoint>>>(endpointKey, endpointTask));
            throw;
        }

        // Keep successful discovery cached so an incorrect configured name remains a clear error.
        if (!endpoint.Tools.TryGetValue(toolName, out var tool))
        {
            throw new InvalidOperationException($"MCP endpoint '{endpointKey}' does not expose configured tool '{toolName}'.");
        }

        logger.LogDebug("Resolved MCP tool {ToolName} from endpoint {EndpointUrl}.", toolName, endpointKey);
        return tool;
    }

    /// <inheritdoc />
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Task<McpEndpoint>[] initializedEndpoints;
        lock (lifetimeGate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            initializedEndpoints = endpoints.Values.Where(endpoint => endpoint.IsValueCreated).Select(endpoint => endpoint.Value).ToArray();
        }

        // A failed initialization must not prevent successful connections from being disposed.
        List<Exception> failures = [];
        foreach (var initialization in initializedEndpoints)
        {
            McpEndpoint endpoint;
            try
            {
                endpoint = await initialization;
            }
            catch when (initialization.IsFaulted || initialization.IsCanceled)
            {
                continue;
            }

            try
            {
                await endpoint.Client.DisposeAsync();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Failed to dispose MCP connections.", failures);
        }
    }

    private async Task<McpEndpoint> ConnectAsync(Uri endpointUri)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = endpointUri },
            httpClientFactory.CreateClient("mcp"), ownsHttpClient: true);
        McpClient? client = null;
        try
        {
            // The SDK negotiates the transport; list tools once and retain their SDK wrappers.
            client = await McpClient.CreateAsync(transport);
            var tools = await client.ListToolsAsync();
            var toolsByName = tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
            logger.LogInformation("Connected to MCP endpoint {EndpointUrl} and discovered {ToolCount} tool(s).", endpointUri, toolsByName.Count);
            return new McpEndpoint(client, toolsByName);
        }
        catch (Exception exception)
        {
            if (client is not null)
            {
                await client.DisposeAsync();
            }
            else
            {
                await transport.DisposeAsync();
            }

            logger.LogError(exception, "Failed to discover tools from MCP endpoint {EndpointUrl}.", endpointUri);
            throw;
        }
    }

    private sealed record McpEndpoint(McpClient Client, IReadOnlyDictionary<string, McpClientTool> Tools);
}
