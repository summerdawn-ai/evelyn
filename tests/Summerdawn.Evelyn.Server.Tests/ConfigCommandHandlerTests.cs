using System.Text.Json.Nodes;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class ConfigCommandHandlerTests
{
    #region Provider

    [Fact]
    public async Task AddProviderAsync_ChatProvider_WritesConfiguredProvider()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddProviderAsync(fixture.Path, "OpenRouter", AgentProviderType.Chat, "https://openrouter.example/v1", "secret", null, CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "Providers": {
                    "OpenRouter": {
                      "Type": "Chat",
                      "BaseUrl": "https://openrouter.example/v1",
                      "ApiKey": "secret"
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
                      "ApiKey": "existing"
                    }
                  }
                }
              }
            }
            """;
        await using var fixture = await SettingsFixture.CreateAsync(json);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Handler.AddProviderAsync(fixture.Path, "Default", AgentProviderType.Chat, "https://other", "new", null,
            CancellationToken.None));

        Assert.Equal(Compact(json), Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateProviderAsync_FoundryProvider_ReplacesOnlySuppliedCredential()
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
                        "CredentialType": "ClientSecretCredential",
                        "TenantId": "old"
                      }
                    }
                  }
                }
              }
            }
            """);

        await fixture.Handler.UpdateProviderAsync(fixture.Path, "Foundry", null, null, null, ["CredentialType=AzureCliCredential", "TenantId=new=tenant"],
            CancellationToken.None);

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
                        "CredentialType": "AzureCliCredential",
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
            [AgentType.Pipeline], CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Agents": {
                  "McpServers": {
                    "Profiles": {
                      "Type": "Http",
                      "Url": "https://mcp.example.com/mcp",
                      "Tools": ["get_profile"],
                      "Agents": ["Pipeline"]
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
            [AgentType.Pipeline], CancellationToken.None);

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
                      "Tools": ["get_profile"],
                      "Agents": ["Pipeline"]
                    }
                  }
                }
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateMcpServerAsync_ReplacesOnlySuppliedStdioSettings()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Evelyn": {
                "Agents": {
                  "McpServers": {
                    "Profiles": {
                      "Type": "Stdio",
                      "Command": "old-command",
                      "Args": ["old-arg"],
                      "Env": {"OLD_KEY": "old-value"},
                      "Tools": ["get_profile"],
                      "Agents": ["Pipeline"]
                    }
                  }
                }
              }
            }
            """);

        await fixture.Handler.UpdateMcpServerAsync(fixture.Path, "Profiles", null, null, "dnx",
            ["Summerdawn.Mcpifier.Server"], ["DOTNET_ROOT=C:\\Program Files\\dotnet"], null, null, CancellationToken.None);

        var server = JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Agents"]!["McpServers"]!["Profiles"];
        Assert.Equal("dnx", server!["Command"]!.GetValue<string>());
        AssertJsonEqual("""["Summerdawn.Mcpifier.Server"]""", server["Args"]!.ToJsonString());
        AssertJsonEqual("""{"DOTNET_ROOT":"C:\\Program Files\\dotnet"}""", server["Env"]!.ToJsonString());
        Assert.Equal("Stdio", server["Type"]!.GetValue<string>());
        Assert.Null(server["Env"]!["OLD_KEY"]);
    }

    #endregion

    #region Agent

    [Fact]
    public async Task AddAgentAsyncAndUpdateAgentAsync_PersistEnumNames()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");
        await fixture.Handler.AddAgentAsync(fixture.Path, AgentType.Pipeline, "Provider", "model", ReasoningEffort.Low, ReasoningOutput.Summary, CancellationToken.None);
        await fixture.Handler.UpdateAgentAsync(fixture.Path, AgentType.Pipeline, null, "replacement-model", ReasoningEffort.High, ReasoningOutput.Full, CancellationToken.None);

        var updated = JsonNode.Parse(await fixture.ReadAsync())!;
        AssertJsonEqual("""{"Provider":"Provider","Model":"replacement-model","ReasoningEffort":"High","ReasoningOutput":"Full"}""",
            updated["Evelyn"]!["Agents"]!["Types"]!["Pipeline"]!.ToJsonString());

        await fixture.Handler.RemoveAgentAsync(fixture.Path, AgentType.Pipeline, CancellationToken.None);
        Assert.Null(JsonNode.Parse(await fixture.ReadAsync())!["Evelyn"]!["Agents"]!["Types"]!["Pipeline"]);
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
        Assert.Contains("Example User", configuration);
    }

    [Fact]
    public async Task UpdateUserAsync_ReplacesOnlySuppliedArray()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Evelyn": {
                "User": {
                  "EmailAddresses": ["old@example.com"],
                  "Names": ["Old"],
                  "ProfileUrls": ["https://old.example"]
                }
              }
            }
            """);

        await fixture.Handler.UpdateUserAsync(fixture.Path, ["new@example.com", "%@example.com"], null, null, CancellationToken.None);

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
    public async Task UpdateAuthenticationAsync_ApiKey_PersistsKeyAndPreservesOtherSettings()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Authentication": {
                "Audience": "evelyn"
              },
              "Evelyn": {
                "DataDirectory": "data"
              }
            }
            """);

        await fixture.Handler.UpdateAuthenticationAsync(fixture.Path, AuthenticationMode.ApiKey, "server-secret", CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Authentication": {
                "Audience": "evelyn",
                "Mode": "ApiKey",
                "ApiKey": "server-secret"
              },
              "Evelyn": {
                "DataDirectory": "data"
              }
            }
            """,
            Compact(await fixture.ReadAsync()));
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

        await fixture.Handler.UpdateAuthenticationAsync(fixture.Path, AuthenticationMode.None, null, CancellationToken.None);

        AssertJsonEqual("""{"Authentication":{"Mode":"None"}}""", Compact(await fixture.ReadAsync()));
    }

    #endregion

    #region Connector

    [Fact]
    public async Task AddMicrosoftConnectorAsync_WritesUserAndUntypedCredential()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddMicrosoftConnectorAsync(fixture.Path, "mailbox@example.com",
            ["CredentialType=ClientSecretCredential", "TenantId=tenant", "ClientId=client", "ClientSecret=secret=part"], null, null, CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Connectors": {
                  "Microsoft": {
                    "UserId": "mailbox@example.com",
                    "Credential": {
                      "CredentialType": "ClientSecretCredential",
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
    public async Task UpdateMicrosoftConnectorAsync_WithTenantOnly_PersistsOnlySuppliedCredential()
    {
        await using var fixture = await SettingsFixture.CreateAsync("""{"Evelyn":{"Connectors":{"Microsoft":{"UserId":"mailbox@example.com"}}}}""");

        await fixture.Handler.UpdateMicrosoftConnectorAsync(fixture.Path, null, ["TenantId=consumers"], [], null, CancellationToken.None);

        AssertJsonEqual(
            """{"Evelyn":{"Connectors":{"Microsoft":{"UserId":"mailbox@example.com","Credential":{"TenantId":"consumers"}}}}}""",
            Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task AddLinkedInConnectorAsync_WritesResourceNamesAndInteractionAge()
    {
        await using var fixture = await SettingsFixture.CreateAsync("{}");

        await fixture.Handler.AddLinkedInConnectorAsync(fixture.Path, "linkedin-user", "access-token", ["Inbox"], "P90D", CancellationToken.None);

        AssertJsonEqual(
            """
            {
              "Evelyn": {
                "Connectors": {
                  "LinkedIn": {
                    "UserId": "linkedin-user",
                    "AccessToken": "access-token",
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

        await Assert.ThrowsAsync<FormatException>(() =>
            fixture.Handler.AddLinkedInConnectorAsync(fixture.Path, "linkedin-user", "access-token", ["Connections"], interactionMaxAge, CancellationToken.None));

        Assert.Equal("{}", Compact(await fixture.ReadAsync()));
    }

    [Fact]
    public async Task UpdateLinkedInConnectorAsync_UpdatesFilterPropertiesIndependentlyAndSupportsReset()
    {
        await using var fixture = await SettingsFixture.CreateAsync(
            """
            {
              "Evelyn": {
                "Connectors": {
                  "LinkedIn": {
                    "UserId": "linkedin-user",
                    "Filter": {
                      "Resources": ["Connections"],
                      "InteractionMaxAge": "P90D"
                    }
                  }
                }
              }
            }
            """);

        await fixture.Handler.UpdateLinkedInConnectorAsync(fixture.Path, null, null, ["Inbox"], null, CancellationToken.None);
        var updated = JsonNode.Parse(await fixture.ReadAsync())!;
        AssertJsonEqual("""{"Resources":["Inbox"],"InteractionMaxAge":"P90D"}""", Compact(updated["Evelyn"]!["Connectors"]!["LinkedIn"]!["Filter"]!.ToJsonString()));

        await fixture.Handler.UpdateLinkedInConnectorAsync(fixture.Path, null, null, ["All"], "None", CancellationToken.None);
        var reset = JsonNode.Parse(await fixture.ReadAsync())!;
        AssertJsonEqual("""{"Resources":null,"InteractionMaxAge":null}""", Compact(reset["Evelyn"]!["Connectors"]!["LinkedIn"]!["Filter"]!.ToJsonString()));
    }

    #endregion

    #region Helpers

    [Fact]
    public void RedactSecrets_RemovesAllCredentialDetails()
    {
        var source = JsonNode.Parse(
            """
            {
              "ApiKey": "api-key",
              "AccessToken": "access-token",
              "Credential": {
                "TenantId": "tenant",
                "ClientSecret": "secret"
              }
            }
            """);

        AssertJsonEqual(
            """
            {
              "ApiKey": "***",
              "AccessToken": "***",
              "Credential": "***"
            }
            """,
            Compact(ConfigCommandHandler.RedactSecrets(source)));
    }

    [Theory]
    [InlineData("apiKey")]
    [InlineData("accesstoken")]
    [InlineData("credential")]
    public void RedactSecrets_SecretPropertiesWithAlternateCasing_RedactsValue(string propertyName)
    {
        var source = new JsonObject
        {
            [propertyName] = "secret",
        };

        var redacted = ConfigCommandHandler.RedactSecrets(source).AsObject();

        Assert.Equal("***", redacted[propertyName]?.GetValue<string>());
    }

    private static string Compact(string json) => Compact(JsonNode.Parse(json));
    private static string Compact(JsonNode? node) => node?.ToJsonString() ?? "null";
    private static void AssertJsonEqual(string expected, string actual) => Assert.Equal(Compact(expected), Compact(actual));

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
