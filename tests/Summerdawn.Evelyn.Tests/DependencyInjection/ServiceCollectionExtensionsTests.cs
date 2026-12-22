using Azure.Identity;

using Microsoft.Identity.Client;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.DependencyInjection;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddEvelynServices_BindsUserIdentityHelperOptionsAndRegistersHelper()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:User:EmailAddresses:0"] = "%@summerdawn.ai",
                    ["Evelyn:User:Names:0"] = "Björn%",
                    ["Evelyn:User:ProfileUrls:0"] = "https://www.linkedin.com/in/singularitopian",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<UserIdentityHelperOptions>>().Value;
        Assert.Equal(["%@summerdawn.ai"], options.User.EmailAddresses);
        Assert.Equal(["Björn%"], options.User.Names);
        Assert.Equal(["https://www.linkedin.com/in/singularitopian"], options.User.ProfileUrls);
        Assert.IsType<UserIdentityHelper>(provider.GetRequiredService<IUserIdentityHelper>());
    }

    [Fact]
    public void AddEvelynServices_BindsPublicSectionAndFeatureOptions()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Agents:Providers:Foundry:Type"] = "FoundryProject",
            ["Evelyn:Agents:Providers:Foundry:BaseUrl"] = "https://foundry.example/api/projects/default",
            ["Evelyn:Agents:Providers:Foundry:Credential:Type"] = "AzureCliCredential",
            ["Evelyn:Agents:Providers:Foundry:Credential:TenantId"] = "tenant",
            ["Evelyn:Agents:Types:Interactive:Provider"] = "Foundry",
            ["Evelyn:Agents:Types:Interactive:Model"] = "model",
            ["Evelyn:Connectors:Microsoft:UserId"] = "owner@example.com",
            ["Evelyn:Connectors:Microsoft:Credential:Type"] = "DefaultAzureCredential",
            ["Evelyn:Connectors:Microsoft:Filter:Resources:0"] = "Email",
            ["Evelyn:Connectors:Microsoft:Filter:InteractionMaxAge"] = "P1Y",
            ["Evelyn:Connectors:LinkedIn:UserId"] = "owner",
            ["Evelyn:Connectors:LinkedIn:Credential:Type"] = "AccessTokenCredential",
            ["Evelyn:Connectors:LinkedIn:Credential:AccessToken"] = "token",
            ["Evelyn:Connectors:LinkedIn:Filter:InteractionMaxAge"] = "P6M",
            ["Evelyn:Pipeline:MaxConcurrentWorkers"] = "7",
            ["Evelyn:Pipeline:FullRollupIntervalDays"] = "3",
        }).Build();

        var section = configuration.GetSection("Evelyn").GetEvelynSection();
        var foundry = Assert.IsType<FoundryProjectProviderDefinition>(section.Agents.Providers["Foundry"]);
        Assert.Equal("AzureCliCredential", foundry.Credential.Type);
        Assert.Equal("tenant", foundry.Credential.TenantId);
        var selected = configuration.GetSection("Evelyn:Agents:Providers:Foundry").GetAgentProviderDefinition();
        Assert.Equal(foundry.Credential.TenantId, Assert.IsType<FoundryProjectProviderDefinition>(selected).Credential.TenantId);
        Assert.Equal("model", section.Agents.Types[AgentType.Interactive].Model);
        Assert.Equal([MicrosoftImportResource.Email], section.Connectors.Microsoft.Filter.Resources);
        Assert.Equal("P1Y", section.Connectors.Microsoft.Filter.InteractionMaxAge);
        Assert.Equal("P6M", section.Connectors.LinkedIn.Filter.InteractionMaxAge);
        Assert.Equal(7, section.Pipeline.MaxConcurrentWorkers);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);
        using var provider = services.BuildServiceProvider();

        var agents = provider.GetRequiredService<IOptions<AgentFactoryOptions>>().Value;
        Assert.Equal(foundry.Credential.TenantId, Assert.IsType<FoundryProjectProviderDefinition>(agents.Providers["Foundry"]).Credential.TenantId);
        Assert.Equal(section.Agents.Types[AgentType.Interactive].Model, agents.Types[AgentType.Interactive].Model);
        var microsoft = provider.GetRequiredService<IOptions<MicrosoftConnectorOptions>>().Value;
        Assert.Equal(section.Connectors.Microsoft.Filter.Resources, microsoft.Filter.Resources);
        Assert.Equal(section.Connectors.Microsoft.Filter.InteractionMaxAge, microsoft.Filter.InteractionMaxAge);
        var linkedIn = provider.GetRequiredService<IOptions<LinkedInConnectorOptions>>().Value;
        Assert.Equal(section.Connectors.LinkedIn.Filter.InteractionMaxAge, linkedIn.Filter.InteractionMaxAge);
        var refinement = provider.GetRequiredService<IOptions<RefinementServiceOptions>>().Value;
        Assert.Equal(section.Pipeline.MaxConcurrentWorkers, refinement.MaxConcurrentWorkers);
        var rollup = provider.GetRequiredService<IOptions<ContactPromptBuilderOptions>>().Value;
        Assert.Equal(3, rollup.FullRollupIntervalDays);
        var orchestrator = provider.GetRequiredService<IOptions<PipelineOrchestratorOptions>>().Value;
        Assert.True(orchestrator.RunMicrosoft);
        Assert.True(orchestrator.RunLinkedIn);
        Assert.Equal(microsoft.Filter.InteractionMaxAge, orchestrator.MicrosoftFilter.InteractionMaxAge);
        Assert.Equal(linkedIn.Filter.InteractionMaxAge, orchestrator.LinkedInFilter.InteractionMaxAge);
    }

    [Fact]
    public void AddEvelynServices_RegistersConfiguredAgentProviderRegistry()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Agents:Providers:interactive-provider:Type"] = nameof(AgentProviderType.Chat),
                    ["Evelyn:Agents:Providers:interactive-provider:BaseUrl"] = "https://interactive-provider.example",
                    ["Evelyn:Agents:Providers:interactive-provider:Credential:ApiKey"] = "test-key-1",
                    ["Evelyn:Agents:Providers:pipeline-provider:Type"] = nameof(AgentProviderType.Responses),
                    ["Evelyn:Agents:Providers:pipeline-provider:BaseUrl"] = "https://pipeline-provider.example",
                    ["Evelyn:Agents:Providers:pipeline-provider:Credential:ApiKey"] = "test-key-2",
                    ["Evelyn:Agents:Providers:foundry-project-provider:Type"] = nameof(AgentProviderType.FoundryProject),
                    ["Evelyn:Agents:Providers:foundry-project-provider:BaseUrl"] = "https://foundry-project.example/api/projects/default",
                    ["Evelyn:Agents:Providers:foundry-project-provider:Credential:Type"] = nameof(DefaultAzureCredential),
                    ["Evelyn:Agents:Types:Interactive:Provider"] = "interactive-provider",
                    ["Evelyn:Agents:Types:Interactive:Model"] = "gpt-4.1",
                    ["Evelyn:Agents:Types:Pipeline:Provider"] = "pipeline-provider",
                    ["Evelyn:Agents:Types:Pipeline:Model"] = "gpt-5-mini",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        var chatClientFactory = provider.GetRequiredService<ChatClientFactory>();

        Assert.NotNull(chatClientFactory.CreateChatClient(AgentType.Interactive, "gpt-4.1"));
        Assert.NotNull(chatClientFactory.CreateChatClient(AgentType.Pipeline, "gpt-5-mini"));
        Assert.NotNull(provider.GetRequiredService<IAIAgentFactory>());
    }

    [Fact]
    public async Task AddEvelynServices_BindsMcpServerOptionsAndRegistersSingletonRegistry()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Agents:McpServers:ExternalContacts:Type"] = "Http",
                    ["Evelyn:Agents:McpServers:ExternalContacts:Url"] = "https://localhost:7025",
                    ["Evelyn:Agents:McpServers:ExternalContacts:Tools:0"] = "lookup_contact",
                    ["Evelyn:Agents:Types:Pipeline:AllowedTools:0"] = "lookup_contact",
                    ["Evelyn:Agents:Types:Interactive:AllowedTools:0"] = "lookup_contact",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        await using var provider = services.BuildServiceProvider();

        var server = Assert.Single(provider.GetRequiredService<IOptions<AgentFactoryOptions>>().Value.McpServers).Value;
        Assert.Equal(McpServerType.Http, server.Type);
        Assert.Equal("https://localhost:7025", server.Url);
        Assert.Equal(["lookup_contact"], server.Tools);
        var agentOptions = provider.GetRequiredService<IOptions<AgentFactoryOptions>>().Value;
        Assert.Equal(["lookup_contact"], agentOptions.Types[AgentType.Pipeline].AllowedTools);
        Assert.Equal(["lookup_contact"], agentOptions.Types[AgentType.Interactive].AllowedTools);
        Assert.Same(provider.GetRequiredService<IMcpToolRegistry>(), provider.GetRequiredService<IMcpToolRegistry>());
    }

    [Fact]
    public async Task AddEvelynServices_BindsStdioMcpServerOptions()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Agents:McpServers:ProfileLoader:Type"] = "Stdio",
                    ["Evelyn:Agents:McpServers:ProfileLoader:Command"] = "dnx",
                    ["Evelyn:Agents:McpServers:ProfileLoader:Args:0"] = "Summerdawn.Mcpifier.Server",
                    ["Evelyn:Agents:McpServers:ProfileLoader:Args:1"] = "--yes",
                    ["Evelyn:Agents:McpServers:ProfileLoader:Env:DOTNET_ROOT"] = "C:\\Program Files\\dotnet",
                    ["Evelyn:Agents:McpServers:ProfileLoader:Tools:0"] = "get_linkedin_profile",
                    ["Evelyn:Agents:Types:Pipeline:AllowedTools:0"] = "get_linkedin_profile",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        await using var provider = services.BuildServiceProvider();

        var server = Assert.Single(provider.GetRequiredService<IOptions<AgentFactoryOptions>>().Value.McpServers).Value;
        Assert.Equal(McpServerType.Stdio, server.Type);
        Assert.Equal("dnx", server.Command);
        Assert.Equal(["Summerdawn.Mcpifier.Server", "--yes"], server.Args);
        Assert.Equal("C:\\Program Files\\dotnet", server.Env["DOTNET_ROOT"]);
    }

    [Fact]
    public void AddEvelynServices_RegistersConfiguredRawRepository()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IEvelynRawRepository>());
    }

    [Fact]
    public void AddEvelynServices_UsesDefaultAzureCredentialWhenMicrosoftCredentialsAreMissing()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<DefaultAzureCredential>(provider.GetRequiredService<TokenCredential>());
    }

    [Fact]
    public void AddEvelynServices_BindsMicrosoftClientSecretCredentialFromConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:Microsoft:Credential:Type"] = nameof(ClientSecretCredential),
                    ["Evelyn:Connectors:Microsoft:Credential:TenantId"] = "tenant-id",
                    ["Evelyn:Connectors:Microsoft:Credential:ClientId"] = "client-id",
                    ["Evelyn:Connectors:Microsoft:Credential:ClientSecret"] = "client-secret",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<ClientSecretCredential>(provider.GetRequiredService<TokenCredential>());
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<MicrosoftGraphAuthenticationSession>());
    }

    [Theory]
    [InlineData("InteractiveLoginCredential")]
    [InlineData("interactivelogincredential")]
    public void AddEvelynServices_RegistersInteractiveLoginCredentialOnlyForMicrosoft(string credentialType)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Connectors:Microsoft:UserId"] = "user@example.com",
            ["Evelyn:Connectors:Microsoft:Credential:Type"] = credentialType,
            ["Evelyn:Connectors:Microsoft:Credential:ClientId"] = "cfd41d5c-3902-4a98-8d74-f6a548a16270",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<InteractiveLoginCredential>(provider.GetRequiredService<TokenCredential>());
        Assert.Same(provider.GetRequiredService<InteractiveLoginCredential>(), provider.GetRequiredService<TokenCredential>());
    }

    [Theory]
    [InlineData(null, "cfd41d5c-3902-4a98-8d74-f6a548a16270")]
    [InlineData("user@example.com", null)]
    [InlineData("user@example.com", "invalid-client-id")]
    public void AddEvelynServices_InteractiveLoginCredentialRejectsIncompleteConfiguration(string? userId, string? clientId)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Connectors:Microsoft:UserId"] = userId,
            ["Evelyn:Connectors:Microsoft:Credential:Type"] = nameof(InteractiveLoginCredential),
            ["Evelyn:Connectors:Microsoft:Credential:ClientId"] = clientId,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<TokenCredential>());
    }

    [Fact]
    public void AddEvelynServices_MicrosoftAuthenticationUsesResolvedConnectorOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(new ConfigurationBuilder().Build());
        services.PostConfigure<MicrosoftConnectorOptions>(options =>
        {
            options.UserId = "user@example.com";
            options.Credential.Type = nameof(InteractiveLoginCredential);
            options.Credential.ClientId = "cfd41d5c-3902-4a98-8d74-f6a548a16270";
            options.Credential.TenantId = "consumers";
        });

        using var provider = services.BuildServiceProvider();

        Assert.IsType<InteractiveLoginCredential>(provider.GetRequiredService<TokenCredential>());
        var application = provider.GetRequiredService<IPublicClientApplication>();
        Assert.Equal("cfd41d5c-3902-4a98-8d74-f6a548a16270", application.AppConfig.ClientId);
        Assert.Contains("/consumers", application.Authority);
    }
}
