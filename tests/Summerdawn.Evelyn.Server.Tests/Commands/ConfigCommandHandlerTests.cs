using System.Text.Json.Nodes;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Security;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class ConfigCommandHandlerTests
{
    #region Provider

    [Fact]
    public async Task AddProviderAsync_ChatProvider_WritesConfiguredProvider()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddProviderAsync(fixture.Path, "OpenRouter", AgentProviderType.Chat, "https://openrouter.example/v1", ["ApiKey=secret"], [], CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "Providers": {
                    "OpenRouter": {
                      "Type": "Chat",
                      "BaseUrl": "https://openrouter.example/v1",
                      "Credential": { "ApiKey": "secret" }
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task AddProviderAsync_ExistingProvider_ThrowsWithoutChangingSettings()
    {
        const string json =
            """
            {
              "Evelyn": {
                "Agents": {
                  "Providers": {
                    "Default": {
                      "Type": "Chat",
                      "BaseUrl": "https://example",
                      "Credential": { "ApiKey": "existing" }
                    }
                  }
                }
              }
            }
            """;
        await using var fixture = await SettingsFixture.CreateAsync(json);

        var exception = await Assert.ThrowsAsync<CommandValidationException>(() =>
            fixture.Handler.AddProviderAsync(fixture.Path, "Default", AgentProviderType.Chat, "https://other", ["ApiKey=new"], [], CancellationToken.None));

        Assert.Equal("Argument 'Default' is invalid. Exists already.", exception.Message);
        Assert.Equal(json, await fixture.ReadAsync());
    }

    [Fact]
    public async Task UpdateProviderAsync_ReplacesCredentialAndPreservesOmittedProviderValues()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Evelyn": {
                "Agents": {
                  "Providers": {
                    "Foundry": {
                      "Type": "FoundryProject",
                      "BaseUrl": "https://foundry.example",
                      "Credential": {
                        "Type": "ClientSecretCredential",
                        "TenantId": "old",
                        "ClientId": "old-client",
                        "ClientSecret": "old-secret"
                      }
                    }
                  }
                }
              }
            }
            """);

        await fixture.Handler.UpdateProviderAsync(fixture.Path, "Foundry", null, null,
            ["Type=AzureCliCredential", "TenantId=new=tenant"], false, [], false, CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "Providers": {
                    "Foundry": {
                      "Type": "FoundryProject",
                      "BaseUrl": "https://foundry.example",
                      "Credential": {
                        "Type": "AzureCliCredential",
                        "TenantId": "new=tenant"
                      }
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    #endregion

    #region MCP

    [Fact]
    public async Task AddMcpServerAsync_WritesUrlProperty()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddMcpServerAsync(fixture.Path, "Profiles", McpServerType.Http, "https://mcp.example.com/mcp", null, [], [], ["get_profile"],
            CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "McpServers": {
                    "Profiles": {
                      "Type": "Http",
                      "Url": "https://mcp.example.com/mcp",
                      "Tools": ["get_profile"]
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task AddMcpServerAsync_StdioServer_WritesCommandArgumentsAndEnvironment()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddMcpServerAsync(fixture.Path, "Profiles", McpServerType.Stdio, null, "dnx",
            ["Summerdawn.Mcpifier.Server", "--yes", "--", "--mode", "stdio"], ["DOTNET_ROOT=C:\\Program Files\\dotnet", "TEST_VALUE=one=two"], ["get_profile"],
            CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "McpServers": {
                    "Profiles": {
                      "Type": "Stdio",
                      "Command": "dnx",
                      "Args": ["Summerdawn.Mcpifier.Server", "--yes", "--", "--mode", "stdio"],
                      "Env": {
                        "DOTNET_ROOT": "C:\\Program Files\\dotnet",
                        "TEST_VALUE": "one=two"
                      },
                      "Tools": ["get_profile"]
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateMcpServerAsync_ReplacesEntryAndPreservesOmittedTypedValues()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"McpServers":{"Profiles":{"Type":"Stdio","Command":"old-command","Args":["old-arg"],
                "Env":{"OLD_KEY":"old-value"},"Tools":["get_profile"],"Extra":"discard"}}}}}
            """);

        await fixture.Handler.UpdateMcpServerAsync(fixture.Path, "Profiles", null, null, "dnx", ["Summerdawn.Mcpifier.Server"], false,
            [@"DOTNET_ROOT=C:\Program Files\dotnet"], false, [], CancellationToken.None);

        AssertJsonEqual("""
            {"Evelyn":{"Agents":{"McpServers":{"Profiles":{"Type":"Stdio","Command":"dnx","Args":["Summerdawn.Mcpifier.Server"],
                "Env":{"DOTNET_ROOT":"C:\\Program Files\\dotnet"},"Tools":["get_profile"]}}}}}
            """, await fixture.ReadAsync());
    }

    #endregion

    #region Agent

    [Fact]
    public async Task AddAgentAsync_PersistsProviderModelAndReasoningOptions()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddAgentAsync(fixture.Path, AgentType.Pipeline, "Provider", "model", null, ReasoningEffort.Low, ReasoningOutput.Summary,
            ["web_search", "get_profile"], CancellationToken.None);

        AssertJsonEqual("""
            {"Evelyn":{"Agents":{"Types":{"Pipeline":{"Provider":"Provider","Model":"model","AllowedTools":["web_search","get_profile"],"ReasoningEffort":"Low","ReasoningOutput":"Summary"}}}}}
            """, await fixture.ReadAsync());
    }

    [Fact]
    public async Task UpdateAgentAsync_ReplacesRoleEntryAndPreservesOmittedProviderAndOtherRoles()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"Types":{
                "Pipeline":{"Provider":"Provider","Model":"old-model","AllowedTools":["old"],"ReasoningEffort":"Low","ReasoningOutput":"Summary","Extra":"discard"},
                "Interactive":{"Provider":"Other","Model":"interactive-model","Extra":"preserve"}}}}}
            """);

        await fixture.Handler.UpdateAgentAsync(fixture.Path, AgentType.Pipeline, null, "replacement-model", null, false, ReasoningEffort.High, false,
            ReasoningOutput.Full, false, ["new", "tool"], false, CancellationToken.None);

        AssertJsonEqual("""
            {"Evelyn":{"Agents":{"Types":{
                "Pipeline":{"Provider":"Provider","Model":"replacement-model","AllowedTools":["new","tool"],"ReasoningEffort":"High","ReasoningOutput":"Full"},
                "Interactive":{"Provider":"Other","Model":"interactive-model","Extra":"preserve"}}}}}
            """, await fixture.ReadAsync());
    }

    [Fact]
    public async Task UpdateAgentAsync_ClearsAllowedTools()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """{"Evelyn":{"Agents":{"Types":{"Pipeline":{"Provider":"Provider","Model":"model","AllowedTools":["one","two"]}}}}}""");

        await fixture.Handler.UpdateAgentAsync(fixture.Path, AgentType.Pipeline, null, null, null, false, null, false, null, false, [], true,
            CancellationToken.None);

        AssertJsonEqual(
            """{"Evelyn":{"Agents":{"Types":{"Pipeline":{"Provider":"Provider","Model":"model"}}}}}""",
            await fixture.ReadAsync());
    }

    [Fact]
    public async Task RemoveAgentAsync_RemovesOnlySelectedRole()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"Types":{"Pipeline":{"Provider":"Provider","Model":"model"},
                "Interactive":{"Provider":"Other","Model":"interactive-model","Extra":"preserve"}}}}}
            """);

        await fixture.Handler.RemoveAgentAsync(fixture.Path, AgentType.Pipeline, CancellationToken.None);

        AssertJsonEqual("""
            {"Evelyn":{"Agents":{"Types":{"Interactive":{"Provider":"Other","Model":"interactive-model","Extra":"preserve"}}}}}
            """, await fixture.ReadAsync());
    }

    #endregion

    #region User

    [Fact]
    public async Task ShowUserAsync_LogsPersistedUserConfiguration()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""{"Evelyn":{"User":{"Names":["Example User"]}}}""");
        var logger = new RecordingLogger();
        var handler = new ConfigCommandHandler(logger);

        await handler.ShowUserAsync(fixture.Path, CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        string configuration = Assert.IsType<string>(entry.Properties["Configuration"]);
        Assert.Equal(LogLevel.Information, entry.Level);
        AssertJsonEqual("""{"Names":["Example User"]}""", configuration);
    }

    [Fact]
    public async Task UpdateUserAsync_ReplacesSectionAndPreservesOmittedIdentityArrays()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Evelyn": {
                "User": {
                  "EmailAddresses": ["old@example.com"],
                  "Names": ["Old"],
                  "ProfileUrls": ["https://old.example"],
                  "Extra": "discard"
                }
              }
            }
            """);

        await fixture.Handler.UpdateUserAsync(fixture.Path, ["new@example.com", "%@example.com"], false, [], false, [], false, CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "User": {
                  "EmailAddresses": ["new@example.com", "%@example.com"],
                  "Names": ["Old"],
                  "ProfileUrls": ["https://old.example"]
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    #endregion

    #region Authentication

    [Fact]
    public async Task ShowAuthenticationAsync_LogsApiKeyWithoutRedacting()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""{"Authentication":{"Mode":"ApiKey","ApiKey":"server-secret"}}""");
        var logger = new RecordingLogger();
        var handler = new ConfigCommandHandler(logger);

        await handler.ShowAuthenticationAsync(fixture.Path, CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        string configuration = Assert.IsType<string>(entry.Properties["Configuration"]);
        Assert.Contains("server-secret", configuration);
        Assert.DoesNotContain("***", configuration);
    }

    [Fact]
    public async Task UpdateAuthenticationAsync_ReplacesAuthenticationSectionAndPreservesUnrelatedSections()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Authentication":{"Mode":"None","Audience":"discard","Extension":{"Enabled":true}},
                "Evelyn":{"DataDirectory":"data","Extra":"preserve"},"Other":{"Enabled":true}}
            """);

        await fixture.Handler.UpdateAuthenticationAsync(fixture.Path, AuthenticationMode.ApiKey, "server-secret", false, CancellationToken.None);

        AssertJsonEqual("""
            {"Authentication":{"Mode":"ApiKey","ApiKey":"server-secret"},
                "Evelyn":{"DataDirectory":"data","Extra":"preserve"},"Other":{"Enabled":true}}
            """, await fixture.ReadAsync());
    }

    [Fact]
    public async Task UpdateAuthenticationAsync_None_RemovesPreviouslyPersistedKey()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Authentication": {
                "Mode": "ApiKey",
                "ApiKey": "old-secret"
              }
            }
            """);

        await fixture.Handler.UpdateAuthenticationAsync(fixture.Path, AuthenticationMode.None, null, false, CancellationToken.None);

        AssertJsonEqual("""{"Authentication":{"Mode":"None"}}""", Compact(await fixture.ReadAsync()));
    }

    #endregion

    #region Connector

    [Fact]
    public async Task AddMicrosoftConnectorAsync_WritesUserAndTypedCredentialSettings()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddMicrosoftConnectorAsync(fixture.Path, "mailbox@example.com", ["Type=ClientSecretCredential", "TenantId=tenant", "ClientId=client",
            "ClientSecret=secret=part"], [], null, CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Connectors": {
                  "Microsoft": {
                    "UserId": "mailbox@example.com",
                    "Credential": {
                      "Type": "ClientSecretCredential",
                      "TenantId": "tenant",
                      "ClientId": "client",
                      "ClientSecret": "secret=part"
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task AddMicrosoftConnectorAsync_WithoutCustomCredential_WritesOnlyUserId()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddMicrosoftConnectorAsync(fixture.Path, "mailbox@example.com", [], [], null, CancellationToken.None);

        AssertJsonEqual(
            """{"Evelyn":{"Connectors":{"Microsoft":{"UserId":"mailbox@example.com"}}}}""",
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateMicrosoftConnectorAsync_ReplacesCredentialWithoutMaterializingDefaults()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Connectors":{"Microsoft":{"UserId":"mailbox@example.com","Credential":{"Type":"ClientSecretCredential",
                "TenantId":"old","ClientId":"old-client","ClientSecret":"old-secret"}}}}}
            """);

        await fixture.Handler.UpdateMicrosoftConnectorAsync(fixture.Path, null, ["TenantId=consumers"], false, [], false, null, false, CancellationToken.None);

        AssertJsonEqual(
            """{"Evelyn":{"Connectors":{"Microsoft":{"UserId":"mailbox@example.com","Credential":{"TenantId":"consumers"}}}}}""",
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task AddLinkedInConnectorAsync_WritesResourceNamesAndInteractionAge()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddLinkedInConnectorAsync(fixture.Path, "linkedin-user", ["AccessToken=access-token"], ["Inbox"], "P90D", CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Connectors": {
                  "LinkedIn": {
                    "UserId": "linkedin-user",
                    "Credential":{"AccessToken":"access-token"},
                    "Filter": {
                      "Resources": ["Inbox"],
                      "InteractionMaxAge": "P90D"
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Theory]
    [InlineData("P0D")]
    [InlineData("invalid")]
    [InlineData("2024-06-01T12:00:00")]
    public async Task AddLinkedInConnectorAsync_WithInvalidInteractionMaxAge_ThrowsWithoutWritingSettings(string interactionMaxAge)
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        var exception = await Assert.ThrowsAsync<CommandValidationException>(() =>
            fixture.Handler.AddLinkedInConnectorAsync(fixture.Path, "linkedin-user", ["AccessToken=access-token"], ["Connections"], interactionMaxAge, CancellationToken.None));

        Assert.Contains("--interaction-max-age", exception.Message);
        Assert.Equal("{}", Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateLinkedInConnectorAsync_ResourcesUpdate_PreservesAgeAndCredentials()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Connectors":{"LinkedIn":{"UserId":"linkedin-user","Credential":{"AccessToken":"token"},
                "Filter":{"Resources":["Connections"],"InteractionMaxAge":"P90D"}}}}}
            """);

        await fixture.Handler.UpdateLinkedInConnectorAsync(fixture.Path, null, [], false, ["Inbox"], false, null, false, CancellationToken.None);

        AssertJsonEqual("""
            {"Evelyn":{"Connectors":{"LinkedIn":{"UserId":"linkedin-user","Credential":{"AccessToken":"token"},
                "Filter":{"Resources":["Inbox"],"InteractionMaxAge":"P90D"}}}}}
            """, await fixture.ReadAsync());
    }

    [Theory]
    [InlineData(true, false, "{\"InteractionMaxAge\":\"P90D\"}")]
    [InlineData(false, true, "{\"Resources\":[\"Connections\"]}")]
    [InlineData(true, true, null)]
    public async Task UpdateLinkedInConnectorAsync_ClearFilterOverrides_PreservesUnclearedValuesAndCredentials(bool clearResources,
        bool clearInteractionMaxAge, string? expectedFilter)
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Connectors":{"LinkedIn":{"UserId":"linkedin-user","Credential":{"AccessToken":"token"},
                "Filter":{"Resources":["Connections"],"InteractionMaxAge":"P90D"}}}}}
            """);

        await fixture.Handler.UpdateLinkedInConnectorAsync(fixture.Path, null, [], false, [], clearResources, null, clearInteractionMaxAge, CancellationToken.None);

        var expected = JsonNode.Parse("""{"UserId":"linkedin-user","Credential":{"AccessToken":"token"}}""")!;
        if (expectedFilter is not null)
        {
            expected["Filter"] = JsonNode.Parse(expectedFilter);
        }

        var actual = JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Connectors"]!["LinkedIn"]!;
        AssertJsonEqual(expected.ToJsonString(), actual.ToJsonString());
    }

    #endregion

    [Fact]
    public async Task UpdateProviderAsync_TypeTransition_RemovesIncompatibleAuthenticationAndUnknownProperties()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"Providers":{"Provider":{"Type":"FoundryProject","BaseUrl":"https://example.test",
                "Credential":{"TenantId":"old"},"Extra":"discard"}},"Other":"preserve"}},"Unrelated":{"Value":true}}
            """);

        await fixture.Handler.UpdateProviderAsync(fixture.Path, "Provider", AgentProviderType.Responses, null, ["ApiKey=key"], false, [], false, CancellationToken.None);

        var settings = JsonNode.Parse(await fixture.ReadAsync())!;
        var provider = settings["Evelyn"]!["Agents"]!["Providers"]!["Provider"]!;
        Assert.Equal("Responses", provider["Type"]!.GetValue<string>());
        Assert.Equal("key", provider["Credential"]!["ApiKey"]!.GetValue<string>());
        Assert.Null(provider["Credential"]!["TenantId"]);
        Assert.Null(provider["Extra"]);
        Assert.Equal("preserve", settings["Evelyn"]!["Agents"]!["Other"]!.GetValue<string>());
        Assert.True(settings["Unrelated"]!["Value"]!.GetValue<bool>());
    }

    [Fact]
    public async Task UpdateUserAsync_RemovesCommentsAndUnknownPropertiesButPreservesUnrelatedSettings()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {
                // Removed on any successful write, including commented-out sections.
                // "Authentication": {"Mode":"None"},
                "Evelyn":{"User":{"Names":["Old"],"Extra":"discard"}},
                "Other":{"Extra":"preserve"}
            }
            """);

        await fixture.Handler.UpdateUserAsync(fixture.Path, [], false, ["New"], false, [], false, CancellationToken.None);

        string text = await fixture.ReadAsync();
        Assert.DoesNotContain("//", text);
        var settings = JsonNode.Parse(text)!;
        Assert.Null(settings["Authentication"]);
        AssertJsonEqual("""{"Names":["New"]}""", settings["Evelyn"]!["User"]!.ToJsonString());
        Assert.Equal("preserve", settings["Other"]!["Extra"]!.GetValue<string>());
    }

    [Fact]
    public async Task UpdateMicrosoftConnectorAsync_ExplicitDefaultCredentialType_PreservesOverride()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""{"Evelyn":{"Connectors":{"Microsoft":{"UserId":"me"}}}}""");

        await fixture.Handler.UpdateMicrosoftConnectorAsync(fixture.Path, null, ["Type=DefaultAzureCredential"], false, [], false, null, false,
            CancellationToken.None);

        Assert.Equal("DefaultAzureCredential", JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Connectors"]!["Microsoft"]!["Credential"]!["Type"]!.GetValue<string>());
    }

    [Fact]
    public async Task UpdateMcpServerAsync_TransportTransition_RemovesInheritedStdioFields()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"McpServers":{"Server":{"Type":"Stdio","Command":"node","Args":["script.js"],"Env":{"TOKEN":"secret"},
                "Tools":["foo"]}}}}}
            """);

        await fixture.Handler.UpdateMcpServerAsync(fixture.Path, "Server", McpServerType.Http, "https://example.test/mcp", null, [], false, [], false, [],
            CancellationToken.None);

        var server = JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Agents"]!["McpServers"]!["Server"]!;
        AssertJsonEqual("""{"Type":"Http","Url":"https://example.test/mcp","Tools":["foo"]}""", server.ToJsonString());
    }

    [Fact]
    public async Task UpdateProviderAsync_ModelEndpoint_ReplacesStoredCredential()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""
            {"Evelyn":{"Agents":{"Providers":{"Chat":{"Type":"Chat","BaseUrl":"https://example.test",
                "Credential":{"Type":"None"}}}}}}
            """);
        await fixture.Handler.UpdateProviderAsync(fixture.Path, "Chat", null, null, ["ApiKey=new"], false, [], false, CancellationToken.None);
        var provider = JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Agents"]!["Providers"]!["Chat"]!;
        AssertJsonEqual("""{"ApiKey":"new"}""", provider["Credential"]!.ToJsonString());
    }

    #region Helpers

    private static string Compact(string json) => Compact(JsonNode.Parse(json));
    private static string Compact(JsonNode? node) => node?.ToJsonString() ?? "null";
    private static void AssertJsonEqual(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), $"Expected JSON: {expected}\nActual JSON: {actual}");

    private sealed class RecordingLogger : ILogger<ConfigCommandHandler>
    {
        internal List<(LogLevel Level, Dictionary<string, object?> Properties)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = (IReadOnlyList<KeyValuePair<string, object?>>)state!;
            Entries.Add((logLevel, properties.ToDictionary(pair => pair.Key, pair => pair.Value)));
        }
    }

    private sealed class SettingsFixture : IAsyncDisposable
    {
        private SettingsFixture(string directory, string path)
        {
            Directory = directory;
            Path = path;
            Handler = new ConfigCommandHandler(NullLogger<ConfigCommandHandler>.Instance);
        }

        internal string Directory { get; }
        internal string Path { get; }
        internal ConfigCommandHandler Handler { get; }

        internal static async Task<SettingsFixture> CreateAsync(string json)
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"evelyn-config-tests-{Guid.NewGuid():N}");
            System.IO.Directory.CreateDirectory(directory);
            string path = System.IO.Path.Combine(directory, "appsettings.json");
            await File.WriteAllTextAsync(path, json, CancellationToken.None);
            return new SettingsFixture(directory, path);
        }

        internal Task<string> ReadAsync() => File.ReadAllTextAsync(Path, CancellationToken.None);

        public ValueTask DisposeAsync()
        {
            System.IO.Directory.Delete(Directory, recursive: true);
            return ValueTask.CompletedTask;
        }
    }

    #endregion
}
