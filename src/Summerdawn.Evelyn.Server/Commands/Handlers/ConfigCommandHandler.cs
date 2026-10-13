using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles persisted configuration commands.
/// </summary>
internal sealed class ConfigCommandHandler(ILogger<ConfigCommandHandler> logger)
{
    /// <summary>
    /// Configures serialized settings document formatting.
    /// </summary>
    private static readonly JsonSerializerOptions ConfigJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    #region Provider

    /// <summary>
    /// Lists persisted providers.
    /// </summary>
    internal Task ListProvidersAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Agents", "Providers"], cancellationToken);

    /// <summary>
    /// Shows one persisted provider.
    /// </summary>
    internal Task ShowProviderAsync(string path, string name, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Agents", "Providers", name], cancellationToken);

    /// <summary>
    /// Adds one persisted provider.
    /// </summary>
    internal Task AddProviderAsync(string path, string name, AgentProviderType type, string baseUrl, string? apiKey, string[]? credential,
        CancellationToken cancellationToken) => MutateAsync(path, root =>
        {
            var providers = Object(root, "Evelyn", "Agents", "Providers");
            if (providers.ContainsKey(name))
            {
                throw new InvalidOperationException($"Provider '{name}' already exists.");
            }

            providers[name] = Provider(type, baseUrl, apiKey, credential);
        }, cancellationToken);

    /// <summary>
    /// Updates one persisted provider.
    /// </summary>
    internal Task UpdateProviderAsync(string path, string name, AgentProviderType? type, string? baseUrl, string? apiKey, string[]? credential,
        CancellationToken cancellationToken) => MutateAsync(path, root =>
        {
            var providers = Object(root, "Evelyn", "Agents", "Providers");
            var provider = RequiredObject(providers, name, "provider");
            RequireUpdate(type, baseUrl, apiKey, credential is { Length: > 0 } ? credential : null);
            if (type is not null)
            {
                provider["Type"] = JsonSerializer.SerializeToNode(type.Value, ConfigJsonOptions);
            }

            if (baseUrl is not null)
            {
                provider["BaseUrl"] = baseUrl;
            }

            if (apiKey is not null)
            {
                provider["ApiKey"] = apiKey;
            }

            if (credential is { Length: > 0 })
            {
                provider["Credential"] = Credential(credential);
            }

            ValidateProvider(provider);
        }, cancellationToken);

    /// <summary>
    /// Removes one persisted provider.
    /// </summary>
    internal Task RemoveProviderAsync(string path, string name, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        if (!Object(root, "Evelyn", "Agents", "Providers").Remove(name))
        {
            throw new InvalidOperationException($"Provider '{name}' does not exist.");
        }
    }, cancellationToken);

    #endregion

    #region Agent

    /// <summary>
    /// Lists persisted agents.
    /// </summary>
    internal Task ListAgentsAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Agents", "Types"], cancellationToken);

    /// <summary>
    /// Shows one persisted agent.
    /// </summary>
    internal Task ShowAgentAsync(string path, AgentType agentType, CancellationToken cancellationToken) =>
        LogSectionAsync(path, ["Evelyn", "Agents", "Types", agentType.ToString()], cancellationToken);

    /// <summary>
    /// Adds one persisted agent.
    /// </summary>
    internal Task AddAgentAsync(string path, AgentType agentType, string provider, string model, ReasoningEffort? reasoningEffort, ReasoningOutput? reasoningOutput, CancellationToken cancellationToken) =>
        MutateAsync(path, root =>
        {
            var agents = Object(root, "Evelyn", "Agents", "Types");
            string type = agentType.ToString();
            if (agents.ContainsKey(type))
            {
                throw new InvalidOperationException($"Agent '{type}' already exists.");
            }

            agents[type] = Agent(provider, model, reasoningEffort, reasoningOutput);
        }, cancellationToken);

    /// <summary>
    /// Updates one persisted agent.
    /// </summary>
    internal Task UpdateAgentAsync(string path, AgentType agentType, string? provider, string? model, ReasoningEffort? reasoningEffort, ReasoningOutput? reasoningOutput, CancellationToken cancellationToken) =>
        MutateAsync(path, root =>
        {
            string type = agentType.ToString();
            var agent = RequiredObject(Object(root, "Evelyn", "Agents", "Types"), type, "agent");
            RequireUpdate(provider, model, reasoningEffort, reasoningOutput);
            if (provider is not null)
            {
                agent["Provider"] = provider;
            }

            if (model is not null)
            {
                agent["Model"] = model;
            }

            if (reasoningEffort is not null)
            {
                agent["ReasoningEffort"] = JsonSerializer.SerializeToNode(reasoningEffort.Value, ConfigJsonOptions);
            }

            if (reasoningOutput is not null)
            {
                agent["ReasoningOutput"] = JsonSerializer.SerializeToNode(reasoningOutput.Value, ConfigJsonOptions);
            }
        }, cancellationToken);

    /// <summary>
    /// Removes one persisted agent.
    /// </summary>
    internal Task RemoveAgentAsync(string path, AgentType agentType, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        string type = agentType.ToString();
        if (!Object(root, "Evelyn", "Agents", "Types").Remove(type))
        {
            throw new InvalidOperationException($"Agent '{type}' does not exist.");
        }
    }, cancellationToken);

    #endregion

    #region Pipeline

    /// <summary>
    /// Shows persisted pipeline worker settings.
    /// </summary>
    internal Task ShowPipelineAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Pipeline"], cancellationToken);

    /// <summary>
    /// Updates the pipeline worker limit.
    /// </summary>
    internal Task UpdatePipelineAsync(string path, int maxConcurrentWorkers, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrentWorkers);
        Object(root, "Evelyn", "Pipeline")["MaxConcurrentWorkers"] = maxConcurrentWorkers;
    }, cancellationToken);

    #endregion

    #region User

    /// <summary>
    /// Shows persisted user identity values.
    /// </summary>
    internal Task ShowUserAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "User"], cancellationToken);

    /// <summary>
    /// Updates persisted user identity values.
    /// </summary>
    internal Task UpdateUserAsync(string path, string[]? emailAddresses, string[]? names, string[]? profileUrls, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        RequireUpdate(
            emailAddresses is { Length: > 0 } ? emailAddresses : null,
            names is { Length: > 0 } ? names : null,
            profileUrls is { Length: > 0 } ? profileUrls : null);
        var user = Object(root, "Evelyn", "User");
        if (emailAddresses is { Length: > 0 })
        {
            user["EmailAddresses"] = Array(emailAddresses);
        }

        if (names is { Length: > 0 })
        {
            user["Names"] = Array(names);
        }

        if (profileUrls is { Length: > 0 })
        {
            user["ProfileUrls"] = Array(profileUrls);
        }
    }, cancellationToken);

    #endregion

    #region Authentication

    /// <summary>
    /// Shows the hosted API authentication settings, including any configured API key.
    /// </summary>
    internal Task ShowAuthenticationAsync(string path, CancellationToken cancellationToken) =>
        LogSectionAsync(path, ["Authentication"], cancellationToken, redactSecrets: false);

    /// <summary>
    /// Updates the hosted API authentication mode and credentials.
    /// </summary>
    internal Task UpdateAuthenticationAsync(string path, AuthenticationMode mode, string? apiKey, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        var authentication = Object(root, "Authentication");
        authentication["Mode"] = JsonSerializer.SerializeToNode(mode, ConfigJsonOptions);
        if (mode == AuthenticationMode.ApiKey)
        {
            authentication["ApiKey"] = apiKey;
        }
        else
        {
            authentication.Remove("ApiKey");
        }
    }, cancellationToken);

    #endregion

    #region Connector

    /// <summary>
    /// Lists persisted connectors.
    /// </summary>
    internal Task ListConnectorsAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Connectors"], cancellationToken);

    /// <summary>
    /// Shows one persisted connector.
    /// </summary>
    internal Task ShowConnectorAsync(string path, string name, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Connectors", ConnectorName(name)], cancellationToken);

    /// <summary>
    /// Adds the Microsoft connector.
    /// </summary>
    internal Task AddMicrosoftConnectorAsync(string path, string userId, string[] credential, string[]? resources,
        string? interactionMaxAge, CancellationToken cancellationToken)
    {
        var connector = Connector(("UserId", userId), ("Credential", credential.Length > 0 ? Credential(credential) : null));
        if (CreateFilter<MicrosoftImportResource>(resources, interactionMaxAge) is { } filter)
        {
            connector["Filter"] = filter;
        }

        return AddConnectorAsync(path, "Microsoft", connector, cancellationToken);
    }

    /// <summary>
    /// Updates the Microsoft connector.
    /// </summary>
    internal Task UpdateMicrosoftConnectorAsync(string path, string? userId, string[]? credential, string[]? resources,
        string? interactionMaxAge, CancellationToken cancellationToken) => UpdateConnectorAsync(path, "Microsoft",
        [("UserId", userId), ("Credential", credential is { Length: > 0 } ? Credential(credential) : null)], cancellationToken,
        CreateFilter<MicrosoftImportResource>(resources, interactionMaxAge));

    /// <summary>
    /// Adds the LinkedIn connector.
    /// </summary>
    internal Task AddLinkedInConnectorAsync(string path, string userId, string accessToken, string[]? resources,
        string? interactionMaxAge, CancellationToken cancellationToken)
    {
        var connector = Connector(("UserId", userId), ("AccessToken", accessToken));
        if (CreateFilter<LinkedInImportResource>(resources, interactionMaxAge) is { } filter)
        {
            connector["Filter"] = filter;
        }

        return AddConnectorAsync(path, "LinkedIn", connector, cancellationToken);
    }

    /// <summary>
    /// Updates the LinkedIn connector.
    /// </summary>
    internal Task UpdateLinkedInConnectorAsync(string path, string? userId, string? accessToken, string[]? resources,
        string? interactionMaxAge, CancellationToken cancellationToken) => UpdateConnectorAsync(path, "LinkedIn",
        [("UserId", userId), ("AccessToken", accessToken)], cancellationToken,
        CreateFilter<LinkedInImportResource>(resources, interactionMaxAge));

    /// <summary>
    /// Removes one persisted connector.
    /// </summary>
    internal Task RemoveConnectorAsync(string path, string name, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        string connectorName = ConnectorName(name);
        if (!Object(root, "Evelyn", "Connectors").Remove(connectorName))
        {
            throw new InvalidOperationException($"Connector '{connectorName}' does not exist.");
        }
    }, cancellationToken);

    #endregion

    #region Mcp

    /// <summary>
    /// Lists persisted external MCP servers.
    /// </summary>
    internal Task ListMcpServersAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Evelyn", "Agents", "McpServers"], cancellationToken);

    /// <summary>
    /// Shows one persisted external MCP server.
    /// </summary>
    internal Task ShowMcpServerAsync(string path, string name, CancellationToken cancellationToken) =>
        LogSectionAsync(path, ["Evelyn", "Agents", "McpServers", name], cancellationToken);

    /// <summary>
    /// Adds one external MCP server configuration.
    /// </summary>
    internal Task AddMcpServerAsync(string path, string name, McpServerType type, string? url, string? command, string[] args, string[] env, string[] tools, AgentType[] agents,
        CancellationToken cancellationToken) => MutateAsync(path, root =>
        {
            var servers = Object(root, "Evelyn", "Agents", "McpServers");
            if (servers.ContainsKey(name))
            {
                throw new InvalidOperationException($"MCP server '{name}' already exists.");
            }

            servers[name] = McpServer(type, url, command, args, env, tools, agents);
        }, cancellationToken);

    /// <summary>
    /// Updates only supplied properties, replacing tool and agent arrays when supplied.
    /// </summary>
    internal Task UpdateMcpServerAsync(string path, string name, McpServerType? type, string? url, string? command, string[]? args, string[]? env,
        string[]? tools, AgentType[]? agents,
        CancellationToken cancellationToken) => MutateAsync(path, root =>
        {
            RequireUpdate(type, url, command, args is { Length: > 0 } ? args : null, env is { Length: > 0 } ? env : null, tools, agents);
            var server = RequiredObject(Object(root, "Evelyn", "Agents", "McpServers"), name, "MCP server");
            if (type is not null)
            {
                server["Type"] = JsonSerializer.SerializeToNode(type.Value, ConfigJsonOptions);
            }

            if (url is not null)
            {
                server["Url"] = url;
            }

            if (command is not null)
            {
                server["Command"] = command;
            }

            if (args is { Length: > 0 })
            {
                server["Args"] = Array(args);
            }

            if (env is { Length: > 0 })
            {
                server["Env"] = Environment(env);
            }

            if (tools is not null)
            {
                server["Tools"] = Array(tools);
            }

            if (agents is not null)
            {
                server["Agents"] = JsonSerializer.SerializeToNode(agents, ConfigJsonOptions);
            }
        }, cancellationToken);

    /// <summary>
    /// Removes one external MCP server configuration without stopping its process.
    /// </summary>
    internal Task RemoveMcpServerAsync(string path, string name, CancellationToken cancellationToken) => MutateAsync(path, root =>
    {
        if (!Object(root, "Evelyn", "Agents", "McpServers").Remove(name))
        {
            throw new InvalidOperationException($"MCP server '{name}' does not exist.");
        }
    }, cancellationToken);

    private static JsonObject McpServer(McpServerType type, string? url, string? command, string[] args, string[] env, string[] tools, AgentType[] agents)
    {
        var server = new JsonObject
        {
            ["Type"] = JsonSerializer.SerializeToNode(type, ConfigJsonOptions),
        };

        if (url is not null)
        {
            server["Url"] = url;
        }

        if (command is not null)
        {
            server["Command"] = command;
        }

        if (args.Length > 0)
        {
            server["Args"] = Array(args);
        }

        if (env.Length > 0)
        {
            server["Env"] = Environment(env);
        }

        server["Tools"] = Array(tools);
        server["Agents"] = JsonSerializer.SerializeToNode(agents, ConfigJsonOptions);
        return server;
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Adds one named connector object.
    /// </summary>
    private async Task AddConnectorAsync(string path, string name, JsonObject connector, CancellationToken cancellationToken) => await MutateAsync(path, root =>
    {
        var connectors = Object(root, "Evelyn", "Connectors");
        if (connectors.ContainsKey(name))
        {
            throw new InvalidOperationException($"Connector '{name}' already exists.");
        }

        connectors[name] = connector;
    }, cancellationToken);

    /// <summary>
    /// Updates supplied properties on one named connector object.
    /// </summary>
    private async Task UpdateConnectorAsync(string path, string name, (string Name, JsonNode? Value)[] values, CancellationToken cancellationToken,
        JsonObject? filterUpdates = null)
    {
        await MutateAsync(path, root =>
        {
            var connector = RequiredObject(Object(root, "Evelyn", "Connectors"), name, "connector");
            RequireUpdate(values.Select(value => (object?)value.Value)
                .Append(filterUpdates is { Count: > 0 } ? filterUpdates : null)
                .ToArray());

            foreach (var (propertyName, value) in values.Where(value => value.Value is not null))
            {
                connector[propertyName] = value;
            }

            if (filterUpdates is not null)
            {
                var filter = Object(connector, "Filter");
                foreach (var (propertyName, value) in filterUpdates)
                {
                    filter[propertyName] = value?.DeepClone();
                }
            }
        }, cancellationToken);
    }

    private static JsonObject? CreateFilter<TResource>(string[]? resources, string? interactionMaxAge)
        where TResource : struct, Enum
    {
        if (resources is not { Length: > 0 } && interactionMaxAge is null)
        {
            return null;
        }

        JsonObject filter = [];
        if (resources is { Length: > 0 })
        {
            filter["Resources"] = ParseResources<TResource>(resources);
        }

        if (interactionMaxAge is not null)
        {
            if (string.Equals(interactionMaxAge, "None", StringComparison.OrdinalIgnoreCase))
            {
                filter["InteractionMaxAge"] = null;
            }
            else
            {
                ImportFilterHelper.ValidateInteractionMaxAge(interactionMaxAge);
                filter["InteractionMaxAge"] = interactionMaxAge;
            }
        }

        return filter;
    }

    private static JsonArray? ParseResources<TResource>(string[] resources)
        where TResource : struct, Enum
    {
        if (resources.Length == 1 && string.Equals(resources[0], "All", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (resources.Length == 1 && string.Equals(resources[0], "None", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        if (resources.Length == 0 || resources.Any(resource =>
                string.Equals(resource, "All", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resource, "None", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Use All or None by itself, or specify one or more resource names.");
        }

        JsonArray result = [];
        foreach (string resource in resources.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Enum.TryParse(resource, ignoreCase: true, out TResource parsed) || !Enum.IsDefined(parsed))
            {
                throw new ArgumentException($"Resource '{resource}' is not supported for this connector.");
            }

            result.Add(JsonSerializer.SerializeToNode(parsed, ConfigJsonOptions));
        }

        return result;
    }

    /// <summary>
    /// Loads, changes, and saves a settings document.
    /// </summary>
    private async Task MutateAsync(string path, Action<JsonObject> mutate, CancellationToken cancellationToken)
    {
        var root = await LoadAsync(path, cancellationToken);
        mutate(root);
        await SaveAsync(path, root, cancellationToken);
        logger.LogInformation("Updated Evelyn configuration in {SettingsPath}.", path);
    }

    /// <summary>
    /// Logs a redacted settings section.
    /// </summary>
    private async Task LogSectionAsync(string path, string[] sections, CancellationToken cancellationToken, bool redactSecrets = true)
    {
        var root = await LoadAsync(path, cancellationToken);
        JsonNode? node = root;
        foreach (string section in sections)
        {
            node = node?[section];
        }

        var configuration = redactSecrets ? RedactSecrets(node) : node?.DeepClone() ?? new JsonObject();
        logger.LogInformation("Configuration in {SettingsPath}: {Configuration}.", path, configuration.ToJsonString(ConfigJsonOptions));
    }

    /// <summary>
    /// Loads a settings document from disk.
    /// </summary>
    private static async Task<JsonObject> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        await using var stream = File.OpenRead(path);
        return (await JsonNode.ParseAsync(stream, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }, cancellationToken: cancellationToken) as JsonObject)
            ?? throw new InvalidOperationException($"Settings file '{path}' must contain a JSON object.");
    }

    /// <summary>
    /// Saves a settings document through a temporary sibling file.
    /// </summary>
    private static async Task SaveAsync(string path, JsonObject root, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, root.ToJsonString(ConfigJsonOptions), cancellationToken);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// Gets or creates an object at a settings path.
    /// </summary>
    private static JsonObject Object(JsonObject root, params string[] path)
    {
        var current = root;
        foreach (string part in path)
        {
            current = current[part] as JsonObject ?? (current[part] = new JsonObject()).AsObject();
        }

        return current;
    }

    /// <summary>
    /// Gets a required named object.
    /// </summary>
    private static JsonObject RequiredObject(JsonObject root, string name, string kind) =>
        root[name] as JsonObject ?? throw new InvalidOperationException($"{kind[..1].ToUpperInvariant()}{kind[1..]} '{name}' does not exist.");

    /// <summary>
    /// Creates a JSON array from string values.
    /// </summary>
    private static JsonArray Array(IEnumerable<string> values)
    {
        JsonArray result = [];
        foreach (string value in values)
        {
            result.Add(value);
        }

        return result;
    }

    /// <summary>
    /// Creates a connector object from supplied properties.
    /// </summary>
    private static JsonObject Connector(params (string Name, object? Value)[] values)
    {
        JsonObject result = [];
        foreach (var (name, value) in values.Where(value => value.Value is not null))
        {
            result[name] = JsonSerializer.SerializeToNode(value);
        }

        return result;
    }

    /// <summary>
    /// Normalizes a connector command name to its settings key.
    /// </summary>
    private static string ConnectorName(string name)
    {
        if (name.Equals("microsoft", StringComparison.OrdinalIgnoreCase))
        {
            return "Microsoft";
        }

        if (name.Equals("linkedin", StringComparison.OrdinalIgnoreCase))
        {
            return "LinkedIn";
        }

        throw new ArgumentException($"Unsupported connector '{name}'.");
    }

    /// <summary>
    /// Creates a credential object from key-value settings.
    /// </summary>
    private static JsonObject Credential(string[] values) => KeyValueObject(values, "Credential", allowEmptyValue: false);

    private static JsonObject Environment(string[] values) => KeyValueObject(values, "Env", allowEmptyValue: true);

    private static JsonObject KeyValueObject(string[] values, string optionName, bool allowEmptyValue)
    {
        if (values.Length == 0)
        {
            throw new ArgumentException($"Specify at least one --{optionName.ToLowerInvariant()} value.");
        }

        var properties = new JsonObject();
        foreach (string value in values)
        {
            int index = value.IndexOf('=');
            if (index <= 0 || (!allowEmptyValue && index == value.Length - 1))
            {
                throw new ArgumentException($"{optionName} entry '{value}' must use KEY=VALUE format.");
            }

            string key = value[..index];
            if (properties.ContainsKey(key))
            {
                throw new ArgumentException($"{optionName} contains duplicate key '{key}'.");
            }

            properties[key] = value[(index + 1)..];
        }

        return properties;
    }

    /// <summary>
    /// Creates a provider object from supplied properties.
    /// </summary>
    private static JsonObject Provider(AgentProviderType type, string baseUrl, string? apiKey, string[]? credential)
    {
        var provider = new JsonObject { ["Type"] = JsonSerializer.SerializeToNode(type, ConfigJsonOptions), ["BaseUrl"] = baseUrl };
        if (apiKey is not null)
        {
            provider["ApiKey"] = apiKey;
        }

        if (credential is { Length: > 0 })
        {
            provider["Credential"] = Credential(credential);
        }

        ValidateProvider(provider);
        return provider;
    }

    /// <summary>
    /// Creates an agent object from supplied properties.
    /// </summary>
    private static JsonObject Agent(string provider, string model, ReasoningEffort? reasoningEffort, ReasoningOutput? reasoningOutput)
    {
        var agent = new JsonObject { ["Provider"] = provider, ["Model"] = model };
        if (reasoningEffort is not null)
        {
            agent["ReasoningEffort"] = JsonSerializer.SerializeToNode(reasoningEffort.Value, ConfigJsonOptions);
        }

        if (reasoningOutput is not null)
        {
            agent["ReasoningOutput"] = JsonSerializer.SerializeToNode(reasoningOutput.Value, ConfigJsonOptions);
        }

        return agent;
    }

    /// <summary>
    /// Validates required provider properties for its type.
    /// </summary>
    private static void ValidateProvider(JsonObject provider)
    {
        string? type = provider["Type"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(provider["BaseUrl"]?.GetValue<string>()))
        {
            throw new ArgumentException("Provider type and base URL are required.");
        }

        if (type is "Chat" or "Responses")
        {
            if (string.IsNullOrWhiteSpace(provider["ApiKey"]?.GetValue<string>()))
            {
                throw new ArgumentException($"Provider type '{type}' requires an API key.");
            }
        }
        else if (type == "FoundryProject")
        {
            if (provider["Credential"] is not JsonObject)
            {
                throw new ArgumentException("Provider type 'FoundryProject' requires --credential values.");
            }
        }
    }

    /// <summary>
    /// Requires at least one supplied update value.
    /// </summary>
    private static void RequireUpdate(params object?[] values)
    {
        if (!values.Any(value => value is not null))
        {
            throw new ArgumentException("Specify at least one value to update.");
        }
    }

    /// <summary>
    /// Creates a copy of a JSON value with secret values redacted.
    /// </summary>
    internal static JsonNode RedactSecrets(JsonNode? node)
    {
        var clone = node?.DeepClone() ?? new JsonObject();

        RedactNode(clone);

        return clone;
    }

    private static void RedactNode(JsonNode value)
    {
        if (value is JsonObject obj)
        {
            foreach (var (key, child) in obj.ToArray())
            {
                if (key.Equals("ApiKey", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Credential", StringComparison.OrdinalIgnoreCase))
                {
                    obj[key] = "***";
                }
                else if (child is not null)
                {
                    RedactNode(child);
                }
            }
        }
        else if (value is JsonArray array)
        {
            foreach (var item in array.Where(item => item is not null))
            {
                RedactNode(item!);
            }
        }
    }

    #endregion
}
