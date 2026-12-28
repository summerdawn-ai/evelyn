using System.Text.Json.Nodes;

using DotMake.CommandLine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Server.Commands;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class ConfigCommandTests
{
    #region Test Data

    private const string McpSettings = """
        {"Evelyn":{"Agents":{"McpServers":{
            "Http":{"Type":"Http","Url":"https://example.test/mcp","Tools":["foo"]},
            "Stdio":{"Type":"Stdio","Command":"node","Args":["script.js"],"Env":{"KEY":"VALUE"},"Tools":["foo"]}}}}}
        """;

    private const string ConfigSettings = """
        {"Authentication":{"Mode":"ApiKey","ApiKey":"host-key"},"Evelyn":{
            "Pipeline":{"MaxConcurrentWorkers":3},
            "User":{"EmailAddresses":["me@example.com"],"Names":["Name"],"ProfileUrls":["https://profile.example/me"]},
            "Connectors":{
                "Microsoft":{"UserId":"me","Credential":{"TenantId":"tenant"},"Filter":{"Resources":["Email"],"InteractionMaxAge":"P90D"}},
                "LinkedIn":{"UserId":"me","Credential":{"AccessToken":"token"},"Filter":{"Resources":["Inbox"],"InteractionMaxAge":"P30D"}}},
            "Agents":{
                "Providers":{
                    "Chat":{"Type":"Chat","BaseUrl":"https://example.test","Credential":{"ApiKey":"model-key"}},
                    "Foundry":{"Type":"FoundryProject","BaseUrl":"https://foundry.example.test","Credential":{"TenantId":"tenant"},"Tools":["web_search"]}},
                "Types":{"Assistant":{"Provider":"Chat","Model":"model","ReasoningEffort":"Low","ReasoningOutput":"Summary"}}}},
            "Other":{"Extra":"preserve"}}
        """;

    #endregion

    #region Common Configuration

    [Theory]
    [InlineData("provider", "update", "Chat")]
    [InlineData("provider", "update", "Foundry")]
    [InlineData("agent", "update", "Assistant")]
    [InlineData("pipeline", "update")]
    [InlineData("user", "update")]
    [InlineData("auth", "update")]
    [InlineData("connector", "update", "microsoft")]
    [InlineData("connector", "update", "linkedin")]
    public async Task Update_NoOptions_PreservesStoredValues(params string[] arguments)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            AssertJsonEqual(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Evelyn:Agents:Providers:Foundry", "{\"Type\":\"FoundryProject\",\"BaseUrl\":\"https://example.test\"}", "provider", "update", "Foundry", "--clear-credential")]
    [InlineData("Evelyn:Agents:Types:Assistant", "{\"Provider\":\"Default\",\"Model\":\"model\",\"AllowedTools\":[\"old-tool\"],\"ReasoningOutput\":\"Summary\"}",
        "agent", "update", "Assistant", "--clear-reasoning-effort")]
    [InlineData("Evelyn:Agents:Types:Assistant", "{\"Provider\":\"Default\",\"Model\":\"model\",\"AllowedTools\":[\"old-tool\"],\"ReasoningEffort\":\"Low\"}",
        "agent", "update", "Assistant", "--clear-reasoning-output")]
    [InlineData("Evelyn:Agents:Types:Assistant", "{\"Provider\":\"Default\",\"Model\":\"model\",\"AllowedTools\":[\"old-tool\"]}",
        "agent", "update", "Assistant", "--clear-reasoning-effort", "--clear-reasoning-output")]
    [InlineData("Evelyn:Pipeline", "{}", "pipeline", "update", "--clear-max-concurrent-workers")]
    [InlineData("Evelyn:User", "{\"EmailAddresses\":[\"me@example.com\"],\"ProfileUrls\":[\"https://profile.example/me\"]}", "user", "update", "--clear-names")]
    [InlineData("Evelyn:User", "{\"Names\":[\"Name\"],\"ProfileUrls\":[\"https://profile.example/me\"]}",
        "user", "update", "--clear-email-addresses")]
    [InlineData("Evelyn:User", "{\"EmailAddresses\":[\"me@example.com\"],\"Names\":[\"Name\"]}",
        "user", "update", "--clear-profile-urls")]
    [InlineData("Evelyn:Connectors:Microsoft", "{\"UserId\":\"me\",\"Filter\":{\"Resources\":[\"Email\"],\"InteractionMaxAge\":\"P90D\"}}",
        "connector", "update", "microsoft", "--clear-credential")]
    [InlineData("Evelyn:Connectors:Microsoft", "{\"UserId\":\"me\",\"Credential\":{\"TenantId\":\"tenant\"},\"Filter\":{\"InteractionMaxAge\":\"P90D\"}}",
        "connector", "update", "microsoft", "--clear-resources")]
    [InlineData("Evelyn:Connectors:Microsoft", "{\"UserId\":\"me\",\"Credential\":{\"TenantId\":\"tenant\"},\"Filter\":{\"Resources\":[\"Email\"]}}",
        "connector", "update", "microsoft", "--clear-interaction-max-age")]
    [InlineData("Evelyn:Connectors:Microsoft", "{\"UserId\":\"me\"}", "connector", "update", "microsoft", "--clear-credential", "--clear-resources", "--clear-interaction-max-age")]
    [InlineData("Evelyn:Agents:McpServers:Stdio", "{\"Type\":\"Stdio\",\"Command\":\"node\",\"Env\":{\"KEY\":\"VALUE\"},\"Tools\":[\"foo\"]}",
        "mcp", "update", "Stdio", "--clear-args")]
    [InlineData("Evelyn:Agents:McpServers:Stdio", "{\"Type\":\"Stdio\",\"Command\":\"node\",\"Args\":[\"file.js\"],\"Tools\":[\"foo\"]}",
        "mcp", "update", "Stdio", "--clear-env")]
    [InlineData("Evelyn:Agents:McpServers:Stdio", "{\"Type\":\"Stdio\",\"Command\":\"node\",\"Tools\":[\"foo\"]}", "mcp", "update", "Stdio", "--clear-args", "--clear-env")]
    public async Task Update_ClearOnly_RemovesOverridesAndPreservesRemainingConfiguration(string sectionPath, string expectedSection, params string[] arguments)
    {
        const string json = """
            {"Evelyn":{"Pipeline":{"MaxConcurrentWorkers":3},"User":{"EmailAddresses":["me@example.com"],"Names":["Name"],"ProfileUrls":["https://profile.example/me"]},
                "Connectors":{"Microsoft":{"UserId":"me","Credential":{"TenantId":"tenant"},"Filter":{"Resources":["Email"],"InteractionMaxAge":"P90D"}}},
                "Agents":{"Providers":{"Foundry":{"Type":"FoundryProject","BaseUrl":"https://example.test","Credential":{"TenantId":"tenant"}}},"Types":{"Assistant":{"Provider":"Default","Model":"model","AllowedTools":["old-tool"],"ReasoningEffort":"Low","ReasoningOutput":"Summary"}},
                    "McpServers":{"Stdio":{"Type":"Stdio","Command":"node","Args":["file.js"],"Env":{"KEY":"VALUE"},"Tools":["foo"]}}}}}
            """;
        await WithSettingsAsync(json, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var expected = JsonNode.Parse(json)!;
            string[] parts = sectionPath.Split(':');
            var parent = expected;
            foreach (string part in parts[..^1])
            {
                parent = parent[part]!;
            }

            parent[parts[^1]] = JsonNode.Parse(expectedSection);
            AssertJsonEqual(expected.ToJsonString(), await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("provider", "add", "New", "--type", "FoundryProject", "--base-url", "https://example.test", "--clear-credential")]
    [InlineData("provider", "add", "New", "--type", "FoundryProject", "--base-url", "https://example.test", "--clear-tools")]
    [InlineData("mcp", "add", "New", "--type", "Stdio", "--command", "node", "--clear-args", "--tools", "foo")]
    public async Task Add_ClearSwitch_IsNotAccepted(params string[] arguments)
    {
        await WithSettingsAsync("{}", async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);
            Assert.Equal(1, exitCode);
            Assert.NotEmpty(error);
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("--model", "agent", "add", "Pipeline", "--provider", "Chat", "--model", "")]
    [InlineData("--provider", "agent", "update", "Assistant", "--provider", "   ")]
    [InlineData("--conversation-token-budget", "agent", "update", "Assistant", "--conversation-token-budget", "0")]
    [InlineData("--max-concurrent-workers", "pipeline", "update", "--max-concurrent-workers", "0")]
    [InlineData("--api-key", "auth", "update", "--api-key", "")]
    [InlineData("--user-id", "connector", "update", "microsoft", "--user-id", "   ")]
    public async Task UpdateOrAdd_InvalidScalar_IsRejectedByParser(string option, params string[] arguments)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(1, exitCode);
            Assert.Contains($"Invalid argument for option '{option}'", error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("--credential", "--clear-credential", "provider", "update", "Foundry", "--credential", "TenantId=new", "--clear-credential")]
    [InlineData("--tools", "--clear-tools", "provider", "update", "Foundry", "--tools", "web_search", "--clear-tools")]
    [InlineData("--conversation-token-budget", "--clear-conversation-token-budget", "agent", "update", "Assistant",
        "--conversation-token-budget", "32000", "--clear-conversation-token-budget")]
    [InlineData("--reasoning-effort", "--clear-reasoning-effort", "agent", "update", "Assistant", "--reasoning-effort", "High", "--clear-reasoning-effort")]
    [InlineData("--reasoning-output", "--clear-reasoning-output", "agent", "update", "Assistant", "--reasoning-output", "Full", "--clear-reasoning-output")]
    [InlineData("--max-concurrent-workers", "--clear-max-concurrent-workers", "pipeline", "update", "--max-concurrent-workers", "5", "--clear-max-concurrent-workers")]
    [InlineData("--email-addresses", "--clear-email-addresses", "user", "update", "--email-addresses", "me@example.com", "--clear-email-addresses")]
    [InlineData("--names", "--clear-names", "user", "update", "--names", "New", "--clear-names")]
    [InlineData("--profile-urls", "--clear-profile-urls", "user", "update", "--profile-urls", "https://profile.example/me", "--clear-profile-urls")]
    [InlineData("--api-key", "--clear-api-key", "auth", "update", "--api-key", "new", "--clear-api-key")]
    [InlineData("--credential", "--clear-credential", "connector", "update", "microsoft", "--credential", "TenantId=new", "--clear-credential")]
    [InlineData("--resources", "--clear-resources", "connector", "update", "microsoft", "--resources", "Contacts", "--clear-resources")]
    [InlineData("--interaction-max-age", "--clear-interaction-max-age", "connector", "update", "microsoft", "--interaction-max-age", "P30D", "--clear-interaction-max-age")]
    [InlineData("--resources", "--clear-resources", "connector", "update", "linkedin", "--resources", "Connections", "--clear-resources")]
    [InlineData("--interaction-max-age", "--clear-interaction-max-age", "connector", "update", "linkedin", "--interaction-max-age", "P30D", "--clear-interaction-max-age")]
    public async Task Update_SetterAndClear_UsesParserOptionGroups(string setter, string clear, params string[] arguments)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(1, exitCode);
            Assert.Contains($"You must specify only one of: {setter}, {clear}", error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Expected Type", "remote", "update", "--credential", "Type=AzureCliCredential")]
    [InlineData("--endpoint", "remote", "update", "--endpoint", "https://example.test/api/a2a?query=1")]
    [InlineData("Assistant", "agent", "add", "Pipeline", "--provider", "Chat", "--model", "model", "--conversation-token-budget", "32000")]
    [InlineData("Expected Type", "provider", "update", "Chat", "--credential", "Type=AzureCliCredential")]
    [InlineData("Unknown property 'ApiKey'.", "provider", "update", "Foundry", "--credential", "ApiKey=key")]
    [InlineData("Unknown property 'TenantId'.", "provider", "add", "New", "--type", "Chat", "--base-url", "https://example.test", "--credential", "TenantId=tenant")]
    [InlineData("Option '--tools' is not allowed if '--type' is 'Chat'.", "provider", "add", "New", "--type", "Chat", "--base-url", "https://example.test", "--tools", "web_search")]
    [InlineData("Option '--tools' is not allowed if '--type' is 'Chat'.", "provider", "update", "Chat", "--tools", "web_search")]
    [InlineData("Unknown property 'TenantId'.", "provider", "update", "Chat", "--type", "Responses", "--credential", "TenantId=tenant")]
    [InlineData("Option '--api-key' is required if '--mode' is 'ApiKey'.", "auth", "update", "--clear-api-key")]
    [InlineData("Option '--api-key' is not allowed if '--mode' is 'None'.", "auth", "update", "--mode", "None", "--api-key", "key")]
    public async Task UpdateOrAdd_ConditionalOptions_ValidateBeforeWriting(string expectedError, params string[] arguments)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(1, exitCode);
            Assert.Contains(expectedError, error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Argument 'Missing' not valid. Must be one of:", "provider", "update", "Missing", "--base-url", "https://example.test")]
    [InlineData("Unknown property 'TenantId'.", "provider", "update", "Chat", "--credential", "TenantId=test")]
    [InlineData("--clear-names", "user", "update", "--names", "New Name", "--clear-names")]
    [InlineData("Option '--api-key' is not allowed if '--mode' is 'None'.", "auth", "update", "--api-key", "new-key")]
    [InlineData("Option '--args' is not allowed if '--type' is 'Http'.", "mcp", "update", "Http", "--args", "child-argument")]
    public async Task Update_InvalidAgainstCurrentSettings_ReportsRelevantValidationWithoutChangingFile(string expectedError, params string[] arguments)
    {
        const string json = """
            {"Authentication":{"Mode":"None"},"Evelyn":{"Agents":{
                "Providers":{"Chat":{"Type":"Chat","BaseUrl":"https://example.test","Credential":{"ApiKey":"secret"}}},
                "McpServers":{"Http":{"Url":"https://example.test/mcp","Tools":["foo"]}}}}}
            """;
        await WithSettingsAsync(json, async path =>
        {
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(1, exitCode);
            Assert.Contains(expectedError, error);
            Assert.DoesNotContain("Exception", error);
            Assert.Equal(json, await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region Provider

    [Fact]
    public async Task ProviderRemove_IncompleteProvider_DoesNotRequireRuntimeBinding()
    {
        const string json = """{"Evelyn":{"Agents":{"Providers":{"Incomplete":{"Credential":{"Type":"None"}}}}}}""";
        await WithSettingsAsync(json, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "provider", "remove", "Incomplete");

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            Assert.Null(JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]!["Incomplete"]);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderAdd_Tools_AreOptionalAndPersistedWhenSelected(bool selectSearch)
    {
        await WithSettingsAsync("{}", async path =>
        {
            string[] arguments = selectSearch
                ? ["provider", "add", "OpenAI", "--type", "Responses", "--base-url", "https://api.openai.com/v1", "--tools", "web_search"]
                : ["provider", "add", "OpenAI", "--type", "Responses", "--base-url", "https://api.openai.com/v1"];
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var provider = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]!["OpenAI"]!;
            if (selectSearch)
            {
                AssertJsonEqual("""["web_search"]""", provider["Tools"]!.ToJsonString());
            }
            else
            {
                Assert.Null(provider["Tools"]);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderUpdate_Tools_ReplacesOrClearsSelection(bool selectSearch)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            string[] arguments = selectSearch
                ? ["provider", "update", "Foundry", "--tools", "web_search"]
                : ["provider", "update", "Foundry", "--clear-tools"];
            var (exitCode, error) = await RunAsync(path, arguments);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var provider = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]!["Foundry"]!;
            if (selectSearch)
            {
                AssertJsonEqual("""["web_search"]""", provider["Tools"]!.ToJsonString());
            }
            else
            {
                Assert.Null(provider["Tools"]);
            }
            Assert.Equal("https://foundry.example.test", provider["BaseUrl"]!.GetValue<string>());
        });
    }

    [Theory]
    [InlineData("Chat", false)]
    [InlineData("Chat", true)]
    [InlineData("Foundry", false)]
    [InlineData("Foundry", true)]
    public async Task ProviderUpdate_ChatWithStoredTools_RequiresExplicitClear(string providerName, bool clearTools)
    {
        var settings = JsonNode.Parse(ConfigSettings)!;
        settings["Evelyn"]!["Agents"]!["Providers"]!["Chat"]!["Tools"] = JsonNode.Parse("""["web_search"]""");
        string json = settings.ToJsonString();
        await WithSettingsAsync(json, async path =>
        {
            string[] typeOptions = providerName == "Foundry" ? ["--type", "Chat", "--clear-credential"] : [];
            string[] clearOptions = clearTools ? ["--clear-tools"] : [];
            var (exitCode, error) = await RunAsync(path, ["provider", "update", providerName, .. typeOptions, .. clearOptions]);

            if (!clearTools)
            {
                Assert.Equal(1, exitCode);
                Assert.Contains("The stored tools are incompatible with 'Chat'. Use '--clear-tools' in the same update.", error);
                Assert.Equal(json, await File.ReadAllTextAsync(path));
                return;
            }

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var provider = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]![providerName]!;
            Assert.Equal("Chat", provider["Type"]!.GetValue<string>());
            Assert.Null(provider["Tools"]);
            Assert.Equal(settings["Evelyn"]!["Agents"]!["Providers"]![providerName]!["BaseUrl"]!.GetValue<string>(),
                provider["BaseUrl"]!.GetValue<string>());
        });
    }

    [Fact]
    public async Task ProviderUpdate_ChatGptLogin_RequiresExplicitClearOnSwitchToChat()
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            Assert.Equal(0, (await RunAsync(path, "provider", "update", "Chat", "--type", "Responses",
                "--base-url", "https://api.openai.com/v1/responses", "--credential", "Type=ChatGptLoginCredential")).ExitCode);
            var provider = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]!["Chat"]!;
            Assert.Equal("Responses", provider["Type"]!.GetValue<string>());
            Assert.Equal("ChatGptLoginCredential", provider["Credential"]!["Type"]!.GetValue<string>());
            Assert.Null(provider["Credential"]!["ApiKey"]);
            Assert.Null(provider["UsesChatGpt"]);

            string before = await File.ReadAllTextAsync(path);
            var (exitCode, error) = await RunAsync(path, "provider", "update", "Chat", "--type", "Chat");
            Assert.Equal(1, exitCode);
            Assert.Contains("--clear-credential", error);
            Assert.Equal(before, await File.ReadAllTextAsync(path));

            Assert.Equal(0, (await RunAsync(path, "provider", "update", "Chat", "--type", "Chat", "--clear-credential")).ExitCode);
            Assert.DoesNotContain("ChatGptLoginCredential", await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Chat", "FoundryProject", "AzureCliCredential")]
    [InlineData("Foundry", "Responses", "None")]
    public async Task ProviderUpdate_IncompatibleStoredCredential_RequiresClearOrReplacement(string name, string type, string replacement)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "provider", "update", name, "--type", type);
            Assert.Equal(1, exitCode);
            Assert.Contains("--clear-credential", error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));

            Assert.Equal(0, (await RunAsync(path, "provider", "update", name, "--type", type, "--credential", $"Type={replacement}")).ExitCode);
            var provider = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["Providers"]![name]!;
            Assert.Equal(type, provider["Type"]!.GetValue<string>());
            Assert.Equal(replacement, provider["Credential"]!["Type"]!.GetValue<string>());
            Assert.Single(provider["Credential"]!.AsObject());
        });
    }

    [Fact]
    public async Task ProviderUpdate_ResponsesToChat_PreservesApiKeyAndRequiresClearingTools()
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            Assert.Equal(0, (await RunAsync(path, "provider", "update", "Chat", "--type", "Responses", "--tools", "web_search")).ExitCode);
            string before = await File.ReadAllTextAsync(path);
            var (exitCode, error) = await RunAsync(path, "provider", "update", "Chat", "--type", "Chat");
            Assert.Equal(1, exitCode);
            Assert.Contains("--clear-tools", error);
            Assert.Equal(before, await File.ReadAllTextAsync(path));

            Assert.Equal(0, (await RunAsync(path, "provider", "update", "Chat", "--type", "Chat", "--clear-tools")).ExitCode);
            AssertJsonEqual(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Responses", "--base-url", "https://example.test/v1/responses", "--credential", "Type=ChatGptLoginCredential")]
    [InlineData("Responses", "--base-url", "https://api.openai.com/v1", "--credential", "Type=ChatGptLoginCredential")]
    [InlineData("Chat", "--base-url", "https://api.openai.com/v1/responses", "--credential", "Type=ChatGptLoginCredential")]
    [InlineData("Responses")]
    public async Task ProviderAdd_IncompatibleOptions_FailsWithoutChangingSettings(params string[] options)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, ["provider", "add", "Plan", "--type", .. options]);
            Assert.Equal(1, exitCode);
            Assert.NotEmpty(error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("web_search_preview")]
    [InlineData("WEB_SEARCH")]
    public async Task ProviderUpdate_UnknownTool_FailsWithoutChangingSettings(string toolName)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "provider", "update", "Foundry", "--tools", toolName);

            Assert.Equal(1, exitCode);
            Assert.NotEmpty(error);
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("add")]
    [InlineData("update")]
    public async Task Provider_ToolsWithoutValues_IsRejectedByParser(string operation)
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            string[] required = operation == "add" ? ["--type", "FoundryProject", "--base-url", "https://example.test"] : [];
            using var output = new StringWriter();
            using var error = new StringWriter();
            int exitCode = await Cli.RunAsync<RootCommand>(
                ["config", "provider", operation, "Foundry", .. required, "--settings", path, "--tools"],
                new CliSettings { Output = output, Error = error, Theme = CliTheme.NoColor });

            Assert.Equal(1, exitCode);
            Assert.Contains("--tools", error.ToString());
            Assert.Equal(ConfigSettings, await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region Agent

    [Theory]
    [InlineData(AgentType.Assistant)]
    [InlineData(AgentType.Federation)]
    public async Task AgentUpdate_ConversationTokenBudget_OverridesAndRestoresRoleDefault(AgentType type)
    {
        await WithSettingsAsync("{}", async path =>
        {
            await using var defaults = ServiceProviderFactory.Build([path], noDefaultSettings: false, verbose: false);
            var types = defaults.GetRequiredService<IOptions<AgentFactoryOptions>>().Value.Types;
            int? defaultBudget = types[type].ConversationTokenBudget;
            Assert.True(defaultBudget > 0);
            Assert.Null(types[AgentType.Pipeline].ConversationTokenBudget);

            string role = type.ToString();
            Assert.Equal(0, (await RunAsync(path, "agent", "add", role, "--provider", "Default", "--model", "model", "--conversation-token-budget", "32000")).ExitCode);
            Assert.Equal(32000, ReadBudget());
            Assert.Equal(0, (await RunAsync(path, "agent", "update", role, "--conversation-token-budget", "16000")).ExitCode);
            Assert.Equal(0, (await RunAsync(path, "agent", "update", role, "--model", "replacement")).ExitCode);
            Assert.Equal(16000, ReadBudget());
            Assert.Equal(0, (await RunAsync(path, "agent", "update", role, "--clear-conversation-token-budget")).ExitCode);
            Assert.Equal(defaultBudget, ReadBudget());
            Assert.Null(ReadBudget(noDefaultSettings: true));

            int? ReadBudget(bool noDefaultSettings = false)
            {
                using var services = ServiceProviderFactory.Build([path], noDefaultSettings, verbose: false);
                return services.GetRequiredService<IOptions<AgentFactoryOptions>>().Value.Types[type].ConversationTokenBudget;
            }
        });
    }

    [Fact]
    public async Task AgentUpdate_AllowedTools_ReplacesAllowedTools()
    {
        await WithSettingsAsync(ConfigSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "agent", "update", "Assistant", "--allowed-tools", "Lookup_Contact", "web_search");

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var settings = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            AssertJsonEqual("""["Lookup_Contact","web_search"]""",
                settings["Evelyn"]!["Agents"]!["Types"]!["Assistant"]!["AllowedTools"]!.ToJsonString());
        });
    }

    #endregion

    #region Authentication

    [Fact]
    public async Task AuthUpdate_ApiKeyOnly_RotatesKeyUsingStoredMode()
    {
        await WithSettingsAsync("""{"Authentication":{"Mode":"ApiKey","ApiKey":"old"}}""", async path =>
        {
            var (exitCode, error) = await RunAsync(path, "auth", "update", "--api-key", "new");

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            AssertJsonEqual("""{"Authentication":{"Mode":"ApiKey","ApiKey":"new"}}""", await File.ReadAllTextAsync(path));
        });
    }

    [Fact]
    public async Task AuthUpdate_ClearRequiredKey_RejectsWithoutChangingFile()
    {
        const string json = """{"Authentication":{"Mode":"ApiKey","ApiKey":"old"}}""";
        await WithSettingsAsync(json, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "auth", "update", "--clear-api-key");
            Assert.Equal(1, exitCode);
            Assert.Contains("--api-key", error);
            Assert.Equal(json, await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region Remote

    [Fact]
    public async Task RemoteUpdate_CreatesAndEditsRemoteWithoutChangingHostedAuthentication()
    {
        const string json = """{"Authentication":{"Mode":"ApiKey","ApiKey":"host-key"},"Evelyn":{}}""";
        await WithSettingsAsync(json, async path =>
        {
            Assert.Equal(0, (await RunAsync(path, "remote", "update", "--endpoint", "https://example.test/api/a2a")).ExitCode);
            Assert.Equal(0, (await RunAsync(path, "remote", "update", "--credential", "ApiKey=remote-key")).ExitCode);
            Assert.Equal(0, (await RunAsync(path, "remote", "show")).ExitCode);
            AssertJsonEqual("""{"Endpoint":"https://example.test/api/a2a","Credential":{"ApiKey":"remote-key"}}""",
                JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Remote"]!.ToJsonString());

            Assert.Equal(0, (await RunAsync(path, "remote", "update", "--clear-endpoint", "--clear-credential")).ExitCode);
            AssertJsonEqual("""{"Authentication":{"Mode":"ApiKey","ApiKey":"host-key"},"Evelyn":{"Remote":{}}}""", await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region User

    [Fact]
    public async Task UserShow_DoesNotRemoveCommentsOrExtraProperties()
    {
        const string json = """
            { // Keep comments in read-only commands.
                "Evelyn":{"User":{"Names":["Name"],"Extra":"preserve"}}
            }
            """;
        await WithSettingsAsync(json, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "user", "show");
            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            Assert.Equal(json, await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region Connectors

    [Theory]
    [InlineData("All")]
    [InlineData("None")]
    public async Task ConnectorAdd_ResourceShortcuts_AreRejected(string resource)
    {
        await WithSettingsAsync("{}", async path =>
        {
            var (exitCode, error) = await RunAsync(path, "connector", "add", "microsoft", "--user-id", "me", "--resources", resource);
            Assert.Equal(1, exitCode);
            Assert.Contains(resource, error);
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region MCP

    [Theory]
    [InlineData("Http")]
    [InlineData("Stdio")]
    public async Task McpUpdate_NoOptions_RetainsStoredValues(string name)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "mcp", "update", name);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            AssertJsonEqual(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Http")]
    [InlineData("Stdio")]
    public async Task McpUpdate_OmittedTypeAndCollections_PreservesStoredConnectionAndTools(string name)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "mcp", "update", name);

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            AssertJsonEqual(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("update")]
    [InlineData("remove")]
    public async Task Mcp_MissingArgument_ListsExistingServersWithoutWriting(string operation)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            string[] updates = operation == "update" ? ["--command", "node"] : [];
            var (exitCode, error) = await RunAsync(path, ["mcp", operation, "Loader", .. updates]);

            Assert.Equal(1, exitCode);
            Assert.Contains($"Argument 'Loader' not valid. Must be one of:{Environment.NewLine}       'Http'{Environment.NewLine}       'Stdio'", error);
            Assert.Equal(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Fact]
    public async Task McpAdd_ExistingArgument_ReportsDuplicateWithoutWriting()
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "mcp", "add", "Http", "--type", "Http", "--url", "https://example.test",
                "--tools", "foo");

            Assert.Equal(1, exitCode);
            Assert.Contains("Argument 'Http' is invalid. Exists already.", error);
            Assert.Equal(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("--args", "--clear-args", "child")]
    [InlineData("--env", "--clear-env", "KEY=VALUE")]
    public async Task McpUpdate_SetterAndClear_UsesBuiltInMutuallyExclusiveGroup(string setter, string clear, string value)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            var (exitCode, error) = await RunAsync(path, "mcp", "update", "Stdio", setter, value, clear);

            Assert.Equal(1, exitCode);
            Assert.Contains($"You must specify only one of: {setter}, {clear}", error);
            Assert.Equal(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("Option '--command' is required if '--type' is 'Stdio'.", "add", "New", "--type", "Stdio")]
    [InlineData("Option '--url' is required if '--type' is 'Http'.", "add", "New", "--type", "Http")]
    [InlineData("Option '--args' is not allowed if '--type' is 'Http'.", "add", "New", "--type", "Http", "--args=child")]
    [InlineData("Option '--command' is not allowed if '--type' is 'Http'.", "add", "New", "--type", "Http", "--command", "node")]
    [InlineData("Option '--url' is not allowed if '--type' is 'Stdio'.", "add", "New", "--type", "Stdio", "--url", "https://example.test")]
    [InlineData("Option '--env' is not allowed if '--type' is 'Http'.", "add", "New", "--type", "Http", "--env", "KEY=VALUE")]
    [InlineData("Option '--clear-args' is not allowed if '--type' is 'Http'.", "update", "Http", "--clear-args")]
    [InlineData("Option '--clear-env' is not allowed if '--type' is 'Http'.", "update", "Http", "--clear-env")]
    [InlineData("Option '--command' is not allowed if '--type' is 'Http'.", "update", "Http", "--command", "node")]
    [InlineData("Option '--url' is not allowed if '--type' is 'Stdio'.", "update", "Stdio", "--url", "https://example.test")]
    [InlineData("Option '--command' is required if '--type' is 'Stdio'.", "update", "Http", "--type", "Stdio")]
    [InlineData("Option '--url' is required if '--type' is 'Http'.", "update", "Stdio", "--type", "Http")]
    [InlineData("Option '--env' is not allowed if '--type' is 'Http'.", "update", "Http", "--type", "Http", "--env", "KEY=VALUE")]
    [InlineData("Option '--url' is not allowed if '--type' is 'Stdio'.", "update", "Stdio", "--type", "Stdio", "--url", "https://example.test")]
    public async Task Mcp_TypeDependentOptions_ReportCliNamesBeforeWriting(string expectedError, params string[] arguments)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            string[] required = arguments[0] == "add" ? ["--tools", "foo"] : [];
            var (exitCode, error) = await RunAsync(path, ["mcp", .. arguments, .. required]);

            Assert.Equal(1, exitCode);
            Assert.Contains(expectedError, error);
            Assert.Equal(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Theory]
    [InlineData("add", "")]
    [InlineData("add", "   ")]
    [InlineData("update", "")]
    [InlineData("update", "   ")]
    public async Task Mcp_CommandWithoutExecutable_IsRejectedByParser(string operation, string command)
    {
        await WithSettingsAsync(McpSettings, async path =>
        {
            string[] required = operation == "add" ? ["--type", "Stdio", "--tools", "foo"] : [];
            var (exitCode, error) = await RunAsync(path, ["mcp", operation, "Stdio", "--command", command, .. required]);

            Assert.Equal(1, exitCode);
            Assert.Contains("Invalid argument for option '--command'", error);
            Assert.Equal(McpSettings, await File.ReadAllTextAsync(path));
        });
    }

    [Fact]
    public async Task McpAdd_SeparatorArgument_PreservesChildArgumentsWithoutReparsing()
    {
        await WithSettingsAsync("{}", async path =>
        {
            var (exitCode, error) = await RunAsync(path, "mcp", "add", "Loader", "--type", "Stdio", "--command", "dnx",
                "--tools", "foo", "--args=Summerdawn.Mcpifier.Server", "--args=--yes", "--args=--", "--args=--mode", "--args=stdio");

            Assert.Equal(0, exitCode);
            Assert.Empty(error);
            var arguments = JsonNode.Parse(await File.ReadAllTextAsync(path))!["Evelyn"]!["Agents"]!["McpServers"]!["Loader"]!["Args"]!.AsArray();
            Assert.Equal(new[] { "Summerdawn.Mcpifier.Server", "--yes", "--", "--mode", "stdio" }, arguments.Select(value => value!.GetValue<string>()));
        });
    }

    [Fact]
    public async Task McpAdd_ConditionalValidation_UsesSameDiagnosticSpacingAsParserValidation()
    {
        await WithSettingsAsync("{}", async path =>
        {
            var (parserExitCode, parserError) = await RunAsync(path, "mcp", "add", "Loader", "--tools", "foo");
            var (handlerExitCode, handlerError) = await RunAsync(path, "mcp", "add", "Loader", "--type", "Stdio", "--tools", "foo");

            Assert.Equal(1, parserExitCode);
            Assert.Equal(1, handlerExitCode);
            Assert.Equal($"Option '--type' is required.{Environment.NewLine}{Environment.NewLine}", parserError);
            Assert.Equal($"Option '--command' is required if '--type' is 'Stdio'.{Environment.NewLine}{Environment.NewLine}", handlerError);
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
        });
    }

    #endregion

    #region Helpers

    private static void AssertJsonEqual(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), $"Expected JSON: {expected}\nActual JSON: {actual}");

    private static async Task<(int ExitCode, string Error)> RunAsync(string path, params string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int exitCode = await Cli.RunAsync<RootCommand>(["config", .. arguments, "--settings", path],
            new CliSettings { Output = output, Error = error, Theme = CliTheme.NoColor });
        return (exitCode, error.ToString());
    }

    private static async Task WithSettingsAsync(string json, Func<string, Task> test)
    {
        string path = Path.Combine(Path.GetTempPath(), $"evelyn-config-command-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, json);
            await test(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion
}
