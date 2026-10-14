using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using ModelContextProtocol.Client;


namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Shares lazy MCP connections and retains server-defined tools for the application lifetime.
/// </summary>
/// <param name="httpClientFactory">Creates the HTTP client used by HTTP transports.</param>
/// <param name="logger">Records discovery and connection failures.</param>
/// <remarks>
/// Successful discovery is reused for each server configuration until disposal. Failed discovery is removed so
/// a later request can retry, while a configured name missing from successful discovery remains a configuration error.
/// </remarks>
public sealed class McpToolRegistry(IHttpClientFactory httpClientFactory, ILogger<McpToolRegistry> logger) : IMcpToolRegistry, IDisposable, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Lazy<Task<McpEndpoint>>> endpoints = new(StringComparer.Ordinal);
    private readonly object lifetimeGate = new();
    private bool disposed;

    /// <inheritdoc />
    public async Task<McpClientTool> GetToolAsync(McpServerDefinition server, string toolName, CancellationToken cancellationToken = default)
    {
        var endpoint = await GetEndpointAsync(server, cancellationToken);
        if (!endpoint.Tools.TryGetValue(toolName, out var tool))
        {
            logger.LogError("MCP server {Server} does not expose configured tool {ToolName}.", endpoint.DisplayName, toolName);
            throw new InvalidOperationException($"MCP server '{endpoint.DisplayName}' does not expose configured tool '{toolName}'.");
        }

        logger.LogDebug("Resolved MCP tool {ToolName} from server {Server}.", toolName, endpoint.DisplayName);
        return tool;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> GetToolNamesAsync(McpServerDefinition server, CancellationToken cancellationToken = default)
    {
        var endpoint = await GetEndpointAsync(server, cancellationToken);
        return endpoint.Tools.Keys.ToArray();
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

    private async Task<McpEndpoint> ConnectAsync(McpServerDefinition server)
    {
        var transport = server.Type switch
        {
            McpServerType.Http => CreateHttpTransport(server),
            McpServerType.Stdio => CreateStdioTransport(server),
            _ => throw new InvalidOperationException($"MCP server has unsupported transport type '{server.Type}'."),
        };

        string displayName = server.Type == McpServerType.Http ? server.Url! : $"stdio:{server.Command}";
        McpClient? client = null;
        try
        {
            // The SDK negotiates the selected transport; list tools once and retain their wrappers.
            client = await McpClient.CreateAsync(transport);
            var tools = await client.ListToolsAsync();
            var toolsByName = tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
            logger.LogInformation("Connected to MCP server {Server} and discovered {ToolCount} tool(s).", displayName, toolsByName.Count);
            return new McpEndpoint(client, toolsByName, displayName);
        }
        catch (Exception exception)
        {
            if (client is not null)
            {
                await client.DisposeAsync();
            }
            else if (transport is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync();
            }
            else if (transport is IDisposable disposable)
            {
                disposable.Dispose();
            }

            logger.LogError(exception, "Failed to connect to or discover tools from MCP server {Server}.", displayName);
            throw;
        }
    }

    private async Task<McpEndpoint> GetEndpointAsync(McpServerDefinition server, CancellationToken cancellationToken)
    {
        string endpointKey = GetEndpointKey(server);
        Lazy<Task<McpEndpoint>> endpointTask;
        Task<McpEndpoint> initialization;
        // Shutdown and initialization share a gate so disposal observes every started connection.
        lock (lifetimeGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            endpointTask = endpoints.GetOrAdd(endpointKey,
                _ => new Lazy<Task<McpEndpoint>>(() => ConnectAsync(server), LazyThreadSafetyMode.ExecutionAndPublication));
            // Lazy shares one discovery task across agents requesting the same server configuration.
            initialization = endpointTask.Value;
        }

        try
        {
            // Cancel this caller's wait without canceling discovery shared by other agents.
            return await initialization.WaitAsync(cancellationToken);
        }
        catch when (initialization.IsFaulted || initialization.IsCanceled)
        {
            // Retry failed or canceled discovery later; cancellation of only a caller's wait leaves shared discovery intact.
            // Remove only this failed attempt; a newer retry for the server must remain cached.
            endpoints.TryRemove(new KeyValuePair<string, Lazy<Task<McpEndpoint>>>(endpointKey, endpointTask));
            throw;
        }
    }

    private IClientTransport CreateHttpTransport(McpServerDefinition server)
    {
        if (!Uri.TryCreate(server.Url, UriKind.Absolute, out var endpointUri) ||
            (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException($"MCP server URL '{server.Url}' must be an absolute HTTP or HTTPS URL.");
        }

        return new HttpClientTransport(new HttpClientTransportOptions { Endpoint = endpointUri },
            httpClientFactory.CreateClient("mcp"), ownsHttpClient: true);
    }

    private static IClientTransport CreateStdioTransport(McpServerDefinition server)
    {
        if (string.IsNullOrWhiteSpace(server.Command))
        {
            throw new InvalidOperationException("A stdio MCP server must configure a command.");
        }

        var environment = StdioClientTransportOptions.GetDefaultEnvironmentVariables();
        foreach (var entry in server.Env)
        {
            environment[entry.Key] = entry.Value;
        }

        return new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = server.Command,
            Arguments = server.Args,
            InheritEnvironmentVariables = false,
            EnvironmentVariables = environment,
            Name = $"stdio:{server.Command}",
        });
    }

    private static string GetEndpointKey(McpServerDefinition server)
    {
        if (server.Type == McpServerType.Http)
        {
            if (string.IsNullOrWhiteSpace(server.Url))
            {
                throw new InvalidOperationException("An HTTP MCP server must configure a URL.");
            }

            return $"http:{server.Url}";
        }

        if (server.Type != McpServerType.Stdio)
        {
            throw new InvalidOperationException($"MCP server has unsupported transport type '{server.Type}'.");
        }

        string configuration = JsonSerializer.Serialize(new
        {
            server.Type,
            server.Command,
            server.Args,
            Env = server.Env.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase),
        });
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(configuration)));
        return $"stdio:{fingerprint}";
    }

    private sealed record McpEndpoint(McpClient Client, IReadOnlyDictionary<string, McpClientTool> Tools, string DisplayName);
}
