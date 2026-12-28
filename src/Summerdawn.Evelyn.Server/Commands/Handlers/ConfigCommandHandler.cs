using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Api.Configuration;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Applies and validates typed configuration changes within one settings file.
/// </summary>
internal sealed class ConfigCommandHandler(ILogger<ConfigCommandHandler> logger)
{
    #region Provider

    /// <summary>
    /// Lists persisted providers with credentials redacted.
    /// </summary>
    internal Task ListProvidersAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "Agents", "Providers"], cancellationToken);

    /// <summary>
    /// Shows one persisted provider with credentials redacted.
    /// </summary>
    internal Task ShowProviderAsync(string path, string name, CancellationToken cancellationToken) =>
        ShowAsync(path, ["Evelyn", "Agents", "Providers", name], cancellationToken);

    /// <summary>
    /// Adds a named provider after validating its authentication and tools.
    /// </summary>
    internal Task AddProviderAsync(string path, string name, AgentProviderType type, string baseUrl, string[] credential, string[] tools,
        CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var provider = CreateProvider(type, baseUrl, KeyValues(credential, "credential"), tools);
        document.Add<object>(provider, "Evelyn", "Agents", "Providers", name);
    }, cancellationToken);

    /// <summary>
    /// Validates and updates a provider using its supplied or stored type.
    /// </summary>
    internal Task UpdateProviderAsync(string path, string name, AgentProviderType? type, string? baseUrl,
        string[] credential, bool clearCredential, string[] tools, bool clearTools, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        // Merge omissions before validation so changing the type cannot silently discard incompatible settings.
        var stored = document.ReadProvider(name);
        bool retainCredential = !clearCredential && credential.Length == 0 && stored.Credential.Count > 0;
        var selectedCredential = retainCredential ? stored.Credential : KeyValues(credential, "credential");
        bool retainTools = !clearTools && tools.Length == 0 && stored.Tools.Length > 0;
        string[] selectedTools = retainTools ? stored.Tools : tools;
        var provider = CreateProvider(type ?? stored.Type, baseUrl ?? stored.BaseUrl, selectedCredential, selectedTools, retainCredential, retainTools);
        document.Update<object>(provider, "Evelyn", "Agents", "Providers", name);
    }, cancellationToken);

    /// <summary>
    /// Removes a persisted provider.
    /// </summary>
    internal Task RemoveProviderAsync(string path, string name, CancellationToken cancellationToken) =>
        MutateAsync(path, document => document.Remove("Evelyn", "Agents", "Providers", name), cancellationToken);

    /// <summary>
    /// Validates the proposed settings and builds the provider definition for both adds and updates.
    /// </summary>
    private static IAgentProviderDefinition CreateProvider(AgentProviderType type, string baseUrl, Dictionary<string, string?> credential,
        string[] tools, bool retainCredential = false, bool retainTools = false)
    {
        // A type change can make stored tools incompatible even when the user omitted '--tools'.
        CommandValidationException.ThrowIf(type == AgentProviderType.Chat && tools.Length > 0, retainTools
            ? "The stored tools are incompatible with 'Chat'. Use '--clear-tools' in the same update."
            : "Option '--tools' is not allowed if '--type' is 'Chat'.");

        CredentialDefinition modelCredential;
        try
        {
            // Validate every retained field against the target type before converting it into a typed credential.
            if (type == AgentProviderType.FoundryProject)
            {
                return new FoundryProjectProviderDefinition { BaseUrl = baseUrl, Credential = AzureCredential(credential, interactive: false), Tools = tools };
            }

            modelCredential = EndpointCredential(credential, allowChatGpt: type == AgentProviderType.Responses);
        }
        catch (CommandValidationException) when (retainCredential)
        {
            throw new CommandValidationException($"The stored credential is incompatible with '{type}'. Use '--credential' or '--clear-credential' in the same update.");
        }

        if (type == AgentProviderType.Chat)
        {
            return new ChatProviderDefinition { BaseUrl = baseUrl, Credential = modelCredential };
        }

        // An edit to the URL alone can invalidate a retained ChatGPT credential. Check the final pair before saving.
        var responses = new ResponsesProviderDefinition { BaseUrl = baseUrl, Credential = modelCredential, Tools = tools };
        if (AgentProviderValidation.GetChatGptEndpointError(responses) is { } error)
        {
            throw new CommandValidationException(error);
        }
        return responses;
    }

    #endregion

    #region Agent

    /// <summary>
    /// Lists persisted agent roles.
    /// </summary>
    internal Task ListAgentsAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "Agents", "Types"], cancellationToken);

    /// <summary>
    /// Shows one persisted agent role.
    /// </summary>
    internal Task ShowAgentAsync(string path, AgentType type, CancellationToken cancellationToken) =>
        ShowAsync(path, ["Evelyn", "Agents", "Types", type.ToString()], cancellationToken);

    /// <summary>
    /// Adds a persisted agent role.
    /// </summary>
    internal Task AddAgentAsync(string path, AgentType type, string provider, string model, int? conversationTokenBudget, ReasoningEffort? reasoningEffort,
        ReasoningOutput? reasoningOutput, string[] tools, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var agent = new AgentTypeDefinition();
        AddOrUpdateAgent(agent, type, provider, model, conversationTokenBudget, false, reasoningEffort, false, reasoningOutput, false, tools, false);
        document.Add(agent, "Evelyn", "Agents", "Types", type.ToString());
    }, cancellationToken);

    /// <summary>
    /// Updates an agent role and optionally removes its overrides.
    /// </summary>
    internal Task UpdateAgentAsync(string path, AgentType type, string? provider, string? model, int? conversationTokenBudget, bool clearConversationTokenBudget,
        ReasoningEffort? reasoningEffort, bool clearReasoningEffort, ReasoningOutput? reasoningOutput, bool clearReasoningOutput, string[] allowedTools,
        bool clearAllowedTools, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var agent = document.Read<AgentTypeDefinition>(required: true, "Evelyn", "Agents", "Types", type.ToString());
        AddOrUpdateAgent(agent, type, provider, model, conversationTokenBudget, clearConversationTokenBudget, reasoningEffort, clearReasoningEffort,
            reasoningOutput, clearReasoningOutput, allowedTools, clearAllowedTools);
        document.Update(agent, "Evelyn", "Agents", "Types", type.ToString());
    }, cancellationToken);

    /// <summary>
    /// Applies supplied agent settings and explicit clears, retaining omitted values.
    /// </summary>
    private static void AddOrUpdateAgent(AgentTypeDefinition agent, AgentType type, string? provider, string? model, int? conversationTokenBudget,
        bool clearConversationTokenBudget, ReasoningEffort? reasoningEffort, bool clearReasoningEffort, ReasoningOutput? reasoningOutput, bool clearReasoningOutput,
        string[] allowedTools, bool clearAllowedTools)
    {
        CommandValidationException.ThrowIf(type == AgentType.Pipeline && (conversationTokenBudget.HasValue || clearConversationTokenBudget),
            "Conversation token budgets are only supported for the Assistant and Federation agent roles.");

        // Omitted hints keep the stored values; clear flags restore the inherited provider behavior.
        agent.Provider = provider ?? agent.Provider;
        agent.Model = model ?? agent.Model;
        agent.ConversationTokenBudget = clearConversationTokenBudget ? null : conversationTokenBudget ?? agent.ConversationTokenBudget;
        agent.ReasoningEffort = clearReasoningEffort ? null : reasoningEffort ?? agent.ReasoningEffort;
        agent.ReasoningOutput = clearReasoningOutput ? null : reasoningOutput ?? agent.ReasoningOutput;
        agent.AllowedTools = clearAllowedTools ? [] : allowedTools.Length > 0 ? allowedTools : agent.AllowedTools;
    }

    /// <summary>
    /// Removes persisted agent role overrides.
    /// </summary>
    internal Task RemoveAgentAsync(string path, AgentType type, CancellationToken cancellationToken) =>
        MutateAsync(path, document => document.Remove("Evelyn", "Agents", "Types", type.ToString()), cancellationToken);

    #endregion

    #region Pipeline and User

    /// <summary>
    /// Shows persisted pipeline overrides.
    /// </summary>
    internal Task ShowPipelineAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "Pipeline"], cancellationToken);

    /// <summary>
    /// Sets or removes the pipeline worker limit override.
    /// </summary>
    internal Task UpdatePipelineAsync(string path, int? maxConcurrentWorkers, bool clearMaxConcurrentWorkers, CancellationToken cancellationToken) =>
        MutateAsync(path, document =>
        {
            var pipeline = document.Read<PipelineSection>(required: false, "Evelyn", "Pipeline");
            // Omission preserves the current limit; an explicit clear restores the default.
            pipeline.MaxConcurrentWorkers = clearMaxConcurrentWorkers ? null : maxConcurrentWorkers ?? pipeline.MaxConcurrentWorkers;
            document.Update(pipeline, "Evelyn", "Pipeline");
        }, cancellationToken);

    /// <summary>
    /// Shows persisted user identity settings.
    /// </summary>
    internal Task ShowUserAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "User"], cancellationToken);

    /// <summary>
    /// Replaces or clears supplied identity arrays while preserving the other typed values.
    /// </summary>
    internal Task UpdateUserAsync(string path, string[] emailAddresses, bool clearEmailAddresses, string[] names, bool clearNames,
        string[] profileUrls, bool clearProfileUrls, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var user = document.Read<UserIdentityDefinition>(required: false, "Evelyn", "User");
        // Empty arrays mean omitted options; clear flags explicitly remove the corresponding overrides.
        user.EmailAddresses = clearEmailAddresses ? [] : emailAddresses.Length > 0 ? emailAddresses : user.EmailAddresses;
        user.Names = clearNames ? [] : names.Length > 0 ? names : user.Names;
        user.ProfileUrls = clearProfileUrls ? [] : profileUrls.Length > 0 ? profileUrls : user.ProfileUrls;
        document.Update(user, "Evelyn", "User");
    }, cancellationToken);

    #endregion

    #region Authentication

    /// <summary>
    /// Shows hosted API authentication settings, including the configured API key.
    /// </summary>
    internal Task ShowAuthenticationAsync(string path, CancellationToken cancellationToken) => LogSectionAsync(path, ["Authentication"], false, cancellationToken);

    /// <summary>
    /// Updates authentication against the current mode, permitting key rotation without repeating the mode.
    /// </summary>
    internal Task UpdateAuthenticationAsync(string path, AuthenticationMode? mode, string? apiKey, bool clearApiKey, CancellationToken cancellationToken) =>
        MutateAsync(path, document =>
        {
            var authentication = document.Read<AuthenticationSection>(required: false, "Authentication");
            ValidateAuthentication(authentication, mode, apiKey, clearApiKey);
            // Disabling authentication removes the key; otherwise omission permits key rotation without repeating the mode.
            authentication.Mode = mode ?? authentication.Mode;
            authentication.ApiKey = clearApiKey || authentication.Mode == AuthenticationMode.None ? null : apiKey ?? authentication.ApiKey;
            document.Update(authentication, "Authentication");
        }, cancellationToken);

    /// <summary>
    /// Checks API-key options against the supplied or stored authentication mode before mutation.
    /// </summary>
    private static void ValidateAuthentication(AuthenticationSection authentication, AuthenticationMode? mode, string? apiKey, bool clearApiKey)
    {
        mode ??= authentication.Mode;
        if (mode == AuthenticationMode.None)
        {
            CommandValidationException.ThrowIf(apiKey is not null, "Option '--api-key' is not allowed if '--mode' is 'None'.");
        }
        else if (mode == AuthenticationMode.ApiKey)
        {
            CommandValidationException.ThrowIf(clearApiKey || (apiKey ?? authentication.ApiKey) is null,
                "Option '--api-key' is required if '--mode' is 'ApiKey'.");
        }
    }

    #endregion

    #region Remote

    /// <summary>
    /// Shows the saved remote settings with secrets redacted.
    /// </summary>
    internal Task ShowRemoteAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "Remote"], cancellationToken);

    /// <summary>
    /// Creates or updates the remote endpoint and credential used by ask --remote.
    /// </summary>
    internal Task UpdateRemoteAsync(string path, string? endpoint, bool clearEndpoint, string[] credential, bool clearCredential,
        CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        if (endpoint is not null)
        {
            CommandValidationException.ThrowIf(!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
                || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0,
                "Option '--endpoint' must be an absolute HTTP or HTTPS URL without user information, a query string or a fragment.");
        }

        var remote = document.Read<A2AClientOptions>(required: false, "Evelyn", "Remote");
        remote.Endpoint = clearEndpoint ? null : endpoint ?? remote.Endpoint;
        if (clearCredential || credential.Length > 0)
        {
            remote.Credential = EndpointCredential(KeyValues(credential, "credential"));
        }

        document.Update(remote, "Evelyn", "Remote");
    }, cancellationToken);

    #endregion

    #region Connector

    /// <summary>
    /// Lists connectors with secrets redacted.
    /// </summary>
    internal Task ListConnectorsAsync(string path, CancellationToken cancellationToken) => ShowAsync(path, ["Evelyn", "Connectors"], cancellationToken);

    /// <summary>
    /// Shows one connector with secrets redacted.
    /// </summary>
    internal Task ShowConnectorAsync(string path, string name, CancellationToken cancellationToken) =>
        ShowAsync(path, ["Evelyn", "Connectors", ConnectorName(name)], cancellationToken);

    /// <summary>
    /// Adds a Microsoft connector with optional credential and resource overrides.
    /// </summary>
    internal Task AddMicrosoftConnectorAsync(string path, string userId, string[] credential, string[] resources, string? interactionMaxAge,
        CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        ValidateInteractionMaxAge(interactionMaxAge);
        var connector = new MicrosoftConnectorSection { Credential = new() };
        AddOrUpdateMicrosoftConnector(connector, userId, credential, false, resources, false, interactionMaxAge, false);
        document.Add(connector, "Evelyn", "Connectors", "Microsoft");
    }, cancellationToken);

    /// <summary>
    /// Updates a Microsoft connector, replacing supplied credentials and optionally removing overrides.
    /// </summary>
    internal Task UpdateMicrosoftConnectorAsync(string path, string? userId, string[] credential, bool clearCredential,
        string[] resources, bool clearResources, string? interactionMaxAge, bool clearInteractionMaxAge, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var connector = document.Read<MicrosoftConnectorSection>(required: true, "Evelyn", "Connectors", "Microsoft");
        ValidateInteractionMaxAge(interactionMaxAge);
        AddOrUpdateMicrosoftConnector(connector, userId, credential, clearCredential, resources, clearResources, interactionMaxAge, clearInteractionMaxAge);
        document.Update(connector, "Evelyn", "Connectors", "Microsoft");
    }, cancellationToken);

    /// <summary>
    /// Applies Microsoft identity, credential, and filter changes while preserving omitted options.
    /// </summary>
    private static void AddOrUpdateMicrosoftConnector(MicrosoftConnectorSection connector, string? userId, string[] credential, bool clearCredential,
        string[] resources, bool clearResources, string? interactionMaxAge, bool clearInteractionMaxAge)
    {
        connector.UserId = userId ?? connector.UserId;
        if (clearCredential || credential.Length > 0)
        {
            connector.Credential = AzureCredential(KeyValues(credential, "credential"), interactive: true);
        }

        // Clearing a filter override restores import defaults, while omission keeps the configured filter.
        connector.Filter ??= new();
        connector.Filter.Resources = clearResources ? null : resources.Length > 0 ? Resources<MicrosoftResource>(resources) : connector.Filter.Resources;
        connector.Filter.InteractionMaxAge = clearInteractionMaxAge ? null : interactionMaxAge ?? connector.Filter.InteractionMaxAge;
    }

    /// <summary>
    /// Adds a LinkedIn connector with optional resource and age filters.
    /// </summary>
    internal Task AddLinkedInConnectorAsync(string path, string userId, string[] credential, string[] resources, string? interactionMaxAge,
        CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        ValidateInteractionMaxAge(interactionMaxAge);
        var connector = new LinkedInConnectorSection();
        AddOrUpdateLinkedInConnector(connector, userId, credential, false, resources, false, interactionMaxAge, false);
        document.Add(connector, "Evelyn", "Connectors", "LinkedIn");
    }, cancellationToken);

    /// <summary>
    /// Updates a LinkedIn connector and optionally removes its resource and age filters.
    /// </summary>
    internal Task UpdateLinkedInConnectorAsync(string path, string? userId, string[] credential, bool clearCredential, string[] resources, bool clearResources,
        string? interactionMaxAge, bool clearInteractionMaxAge, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var connector = document.Read<LinkedInConnectorSection>(required: true, "Evelyn", "Connectors", "LinkedIn");
        ValidateInteractionMaxAge(interactionMaxAge);
        AddOrUpdateLinkedInConnector(connector, userId, credential, clearCredential, resources, clearResources, interactionMaxAge, clearInteractionMaxAge);
        document.Update(connector, "Evelyn", "Connectors", "LinkedIn");
    }, cancellationToken);

    /// <summary>
    /// Applies LinkedIn identity and filter changes while preserving omitted options.
    /// </summary>
    private static void AddOrUpdateLinkedInConnector(LinkedInConnectorSection connector, string? userId, string[] credential, bool clearCredential,
        string[] resources, bool clearResources, string? interactionMaxAge, bool clearInteractionMaxAge)
    {
        connector.UserId = userId ?? connector.UserId;
        if (clearCredential || credential.Length > 0)
        {
            var fields = Credential(KeyValues(credential, "credential"), ["Type", "AccessToken"], ["InteractiveLoginCredential", "AccessTokenCredential"]);
            connector.Credential = new() { Type = fields.GetValueOrDefault("Type"), AccessToken = fields.GetValueOrDefault("AccessToken") };
        }

        // Empty resource arrays preserve the selection; explicit clears restore unrestricted import.
        connector.Filter ??= new();
        connector.Filter.Resources = clearResources ? null : resources.Length > 0 ? Resources<LinkedInResource>(resources) : connector.Filter.Resources;
        connector.Filter.InteractionMaxAge = clearInteractionMaxAge ? null : interactionMaxAge ?? connector.Filter.InteractionMaxAge;
    }

    /// <summary>
    /// Removes a connector so its source is no longer imported.
    /// </summary>
    internal Task RemoveConnectorAsync(string path, string name, CancellationToken cancellationToken) =>
        MutateAsync(path, document => document.Remove("Evelyn", "Connectors", ConnectorName(name)), cancellationToken);

    private static string ConnectorName(string name) => name.ToLowerInvariant() switch
    {
        "microsoft" => "Microsoft",
        "linkedin" => "LinkedIn",
        _ => name,
    };

    #endregion

    #region MCP

    /// <summary>
    /// Lists configured MCP servers with secrets redacted.
    /// </summary>
    internal Task ListMcpServersAsync(string path, CancellationToken cancellationToken) =>
        ShowAsync(path, ["Evelyn", "Agents", "McpServers"], cancellationToken);

    /// <summary>
    /// Shows one configured MCP server with secrets redacted.
    /// </summary>
    internal Task ShowMcpServerAsync(string path, string name, CancellationToken cancellationToken) =>
        ShowAsync(path, ["Evelyn", "Agents", "McpServers", name], cancellationToken);

    /// <summary>
    /// Validates supplied MCP options before adding a complete server entry.
    /// </summary>
    internal Task AddMcpServerAsync(string path, string name, McpServerType type, string? url, string? command, string[] args, string[] env,
        string[] tools, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        ValidateMcpServer(server: null, type, url, command, args, false, env, false);
        var server = new McpServerDefinition();
        AddOrUpdateMcpServer(server, type, url, command, args, false, env, false, tools);
        document.Add(server, "Evelyn", "Agents", "McpServers", name);
    }, cancellationToken);

    /// <summary>
    /// Uses the stored transport and required values to validate an update before changing the entry.
    /// </summary>
    internal Task UpdateMcpServerAsync(string path, string name, McpServerType? type, string? url, string? command, string[] args, bool clearArgs,
        string[] env, bool clearEnv, string[] tools, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        var server = document.Read<McpServerDefinition>(required: true, "Evelyn", "Agents", "McpServers", name);
        ValidateMcpServer(server, type, url, command, args, clearArgs, env, clearEnv);
        AddOrUpdateMcpServer(server, type, url, command, args, clearArgs, env, clearEnv, tools);
        document.Update(server, "Evelyn", "Agents", "McpServers", name);
    }, cancellationToken);

    /// <summary>
    /// Checks transport-dependent CLI options against supplied and, for updates, stored required values.
    /// </summary>
    private static void ValidateMcpServer(McpServerDefinition? server, McpServerType? type, string? url, string? command, string[] args, bool clearArgs,
        string[] env, bool clearEnv)
    {
        type ??= server?.Type;
        if (type == McpServerType.Http)
        {
            CommandValidationException.ThrowIf(command is not null, "Option '--command' is not allowed if '--type' is 'Http'.");
            CommandValidationException.ThrowIf(args.Length > 0, "Option '--args' is not allowed if '--type' is 'Http'.");
            CommandValidationException.ThrowIf(env.Length > 0, "Option '--env' is not allowed if '--type' is 'Http'.");
            CommandValidationException.ThrowIf(clearArgs, "Option '--clear-args' is not allowed if '--type' is 'Http'.");
            CommandValidationException.ThrowIf(clearEnv, "Option '--clear-env' is not allowed if '--type' is 'Http'.");
            CommandValidationException.ThrowIf((url ?? server?.Url) is null, "Option '--url' is required if '--type' is 'Http'.");
        }
        else if (type == McpServerType.Stdio)
        {
            CommandValidationException.ThrowIf(url is not null, "Option '--url' is not allowed if '--type' is 'Stdio'.");
            CommandValidationException.ThrowIf((command ?? server?.Command) is null,
                "Option '--command' is required if '--type' is 'Stdio'.");
        }
    }

    /// <summary>
    /// Applies validated supplied values, retaining omissions and removing settings for the other transport.
    /// </summary>
    private static void AddOrUpdateMcpServer(McpServerDefinition server, McpServerType? type, string? url, string? command, string[] args, bool clearArgs,
        string[] env, bool clearEnv, string[] tools)
    {
        // Parse before mutation so malformed environment entries cannot partially change the candidate.
        var environment = env.Length > 0 ? KeyValues(env, "env", true) : null;
        // Keep the stored transport when --type is omitted.
        type ??= server.Type;
        server.Type = type.Value;

        // Remove settings for the other transport before applying the validated changes.
        if (type == McpServerType.Http)
        {
            server.Command = null;
            server.Args = [];
            server.Env = new(StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            server.Url = null;
        }

        // Null scalar values and empty arrays mean omitted options, so retain their stored values.
        // Clear flags explicitly remove overrides and take precedence over omission.
        server.Url = url ?? server.Url;
        server.Command = command ?? server.Command;
        server.Args = clearArgs ? [] : args.Length > 0 ? args : server.Args;
        server.Env = clearEnv ? new(StringComparer.OrdinalIgnoreCase) : environment ?? server.Env;
        server.Tools = tools.Length > 0 ? tools : server.Tools;
    }

    /// <summary>
    /// Removes the named MCP entry, reporting a missing target through the document.
    /// </summary>
    internal Task RemoveMcpServerAsync(string path, string name, CancellationToken cancellationToken) => MutateAsync(path, document =>
    {
        document.Remove("Evelyn", "Agents", "McpServers", name);
    }, cancellationToken);

    #endregion

    /// <summary>
    /// Loads and saves once, writing only after the typed candidate passes validation.
    /// </summary>
    private async Task MutateAsync(string path, Action<ConfigSettingsDocument> mutate, CancellationToken cancellationToken)
    {
        var document = await ConfigSettingsDocument.LoadAsync(path, cancellationToken);
        mutate(document);
        await document.SaveAsync(path, cancellationToken);
        logger.LogInformation("Updated Evelyn configuration in {SettingsPath}.", path);
    }

    private Task ShowAsync(string path, string[] sections, CancellationToken cancellationToken) => LogSectionAsync(path, sections, true, cancellationToken);

    /// <summary>
    /// Reads and displays a persisted settings section without rewriting the file.
    /// </summary>
    private async Task LogSectionAsync(string path, string[] sections, bool redactSecrets, CancellationToken cancellationToken)
    {
        var document = await ConfigSettingsDocument.LoadAsync(path, cancellationToken);
        logger.LogInformation("Configuration in {SettingsPath}: {Configuration}.", path, document.Format(redactSecrets, sections));
    }

    #region Configuration Values

    /// <summary>
    /// Parses KEY=VALUE entries at the first equals sign, preserving equals signs in values.
    /// </summary>
    private static Dictionary<string, string?> KeyValues(string[] values, string option, bool allowEmpty = false)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in values)
        {
            int separator = value.IndexOf('=');
            if (separator <= 0 || string.IsNullOrWhiteSpace(value[..separator]) || (!allowEmpty && separator == value.Length - 1))
            {
                throw new CommandValidationException($"Option '--{option}' is invalid. Entries must use KEY=VALUE format.");
            }

            if (!result.TryAdd(value[..separator], value[(separator + 1)..]))
            {
                throw new CommandValidationException($"Option '--{option}' is invalid. Duplicate key '{value[..separator]}'.");
            }
        }

        return result;
    }

    /// <summary>
    /// Parses a replacement credential for a model or remote endpoint.
    /// </summary>
    private static CredentialDefinition EndpointCredential(Dictionary<string, string?> values, bool allowChatGpt = false)
    {
        string[] types = allowChatGpt ? ["ApiKeyCredential", "ChatGptLoginCredential", "None"] : ["ApiKeyCredential", "None"];
        var fields = Credential(values, ["Type", "ApiKey"], types);
        return new() { Type = fields.GetValueOrDefault("Type"), ApiKey = fields.GetValueOrDefault("ApiKey") };
    }

    /// <summary>
    /// Parses a replacement Azure credential subsection using the supported typed properties.
    /// </summary>
    private static AzureCredentialDefinition AzureCredential(Dictionary<string, string?> values, bool interactive)
    {
        string[] types = ["DefaultAzureCredential", "ManagedIdentityCredential", "AzureCliCredential", "ClientSecretCredential"];
        var fields = Credential(values, ["Type", "TenantId", "ClientId", "ClientSecret"], interactive ? [.. types, "InteractiveLoginCredential"] : types);
        return new()
        {
            Type = fields.GetValueOrDefault("Type"),
            TenantId = fields.GetValueOrDefault("TenantId"),
            ClientId = fields.GetValueOrDefault("ClientId"),
            ClientSecret = fields.GetValueOrDefault("ClientSecret"),
        };
    }

    /// <summary>
    /// Parses a complete credential override without requiring secrets supplied by other configuration sources.
    /// </summary>
    private static Dictionary<string, string?> Credential(Dictionary<string, string?> values, string[] properties, string[] types)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in values)
        {
            string property = properties.FirstOrDefault(name => name.Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? throw new CommandValidationException($"Option '--credential' is invalid. Unknown property '{key}'.");
            result.Add(property, value);
        }

        CommandValidationException.ThrowIf(result.TryGetValue("Type", out string? type) && !types.Contains(type, StringComparer.OrdinalIgnoreCase),
            $"Option '--credential' is invalid. Expected Type to be one of {string.Join(", ", types)}.");

        return result;
    }

    /// <summary>
    /// Parses explicit resource names; an omitted selection imports all resources.
    /// </summary>
    private static T[]? Resources<T>(string[] values) where T : struct, Enum => values.Length == 0 ? null
        : values.Distinct(StringComparer.OrdinalIgnoreCase).Select(value => Enum.Parse<T>(value, ignoreCase: true)).ToArray();

    /// <summary>
    /// Checks interaction-age syntax without making a remote request.
    /// </summary>
    private static void ValidateInteractionMaxAge(string? value)
    {
        try
        {
            ImportFilterHelper.ValidateInteractionMaxAge(value);
        }
        catch (FormatException)
        {
            throw new CommandValidationException("Option '--interaction-max-age' is invalid. Specify a positive ISO 8601 duration or a timestamp with a time-zone offset.");
        }
    }

    #endregion
}
