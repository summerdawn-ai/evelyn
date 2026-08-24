using Azure.Identity;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Raw;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.DependencyInjection;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddEvelynServices_DoesNotRegisterApifyClientWhenApiKeyIsMissing()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:Apify:LinkedInProfileActor"] = "harvestapi~linkedin-profile-scraper",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.Null(provider.GetService<ApifyLinkedInProfileClient>());
        Assert.IsType<CachingLinkedInProfileClient>(provider.GetRequiredService<ILinkedInProfileClient>());
    }

    [Fact]
    public void AddEvelynServices_RegistersApifyClientWhenApiKeyIsConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:Apify:ApiKey"] = "test-key",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<ApifyLinkedInProfileClient>());
        Assert.IsType<CachingLinkedInProfileClient>(provider.GetRequiredService<ILinkedInProfileClient>());
    }

    [Fact]
    public void AddEvelynServices_UsesEvelynOptionsDefaultsWhenValuesAreUnset()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<CachingLinkedInProfileClient>(provider.GetRequiredService<ILinkedInProfileClient>());
    }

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
    public void AddEvelynServices_RegistersNamedAgentProvidersFromProvidersSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Agents:Providers:query-provider:Type"] = nameof(AgentProviderType.Chat),
                    ["Evelyn:Agents:Providers:query-provider:BaseUrl"] = "https://query-provider.example",
                    ["Evelyn:Agents:Providers:query-provider:ApiKey"] = "test-key-1",
                    ["Evelyn:Agents:Providers:query-provider:MaxConcurrentSessions"] = "2",
                    ["Evelyn:Agents:Providers:refinement-provider:Type"] = nameof(AgentProviderType.Responses),
                    ["Evelyn:Agents:Providers:refinement-provider:BaseUrl"] = "https://refinement-provider.example",
                    ["Evelyn:Agents:Providers:refinement-provider:ApiKey"] = "test-key-2",
                    ["Evelyn:Agents:Providers:foundry-project-provider:Type"] = nameof(AgentProviderType.FoundryProject),
                    ["Evelyn:Agents:Providers:foundry-project-provider:BaseUrl"] = "https://foundry-project.example/api/projects/default",
                    ["Evelyn:Agents:Providers:foundry-project-provider:Credential:CredentialType"] = nameof(DefaultAzureCredential),
                    ["Evelyn:Agents:Providers:foundry-project-provider:MaxConcurrentSessions"] = "3",
                    ["Evelyn:Agents:Types:Query:Provider"] = "query-provider",
                    ["Evelyn:Agents:Types:Query:Model"] = "gpt-4.1",
                    ["Evelyn:Agents:Types:Refinement:Provider"] = "refinement-provider",
                    ["Evelyn:Agents:Types:Refinement:Model"] = "gpt-5-mini",
                    ["Evelyn:Agents:Types:Project:Provider"] = "foundry-project-provider",
                    ["Evelyn:Agents:Types:Project:Model"] = "gpt-5.4",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        var chatClientFactory = provider.GetRequiredService<ChatClientFactory>();

        Assert.Contains("query-provider", chatClientFactory.ProviderKeys);
        Assert.Contains("refinement-provider", chatClientFactory.ProviderKeys);
        Assert.Contains("foundry-project-provider", chatClientFactory.ProviderKeys);
        Assert.Contains("Query", chatClientFactory.AgentTypeKeys);
        Assert.NotNull(chatClientFactory.GetOpenAIClient("query-provider"));
        Assert.NotNull(chatClientFactory.GetOpenAIClient("refinement-provider"));
        Assert.NotNull(chatClientFactory.GetOpenAIClient("foundry-project-provider"));
        Assert.IsType<ThrottledChatClient>(chatClientFactory.CreateChatClient("Query"));
        Assert.IsNotType<ThrottledChatClient>(chatClientFactory.CreateChatClient("Refinement"));
        Assert.IsType<ThrottledChatClient>(chatClientFactory.CreateChatClient("Project"));
        Assert.NotNull(provider.GetRequiredService<IAIAgentFactory>());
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
    public void AddEvelynServices_ThrowsClearErrorWhenMicrosoftCredentialsAreMissing()
    {
        var configuration = new ConfigurationBuilder().Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<ArgumentException>(() => provider.GetRequiredService<TokenCredential>());
        Assert.Contains("Unsupported credential type", exception.Message);
    }

    [Fact]
    public void AddEvelynServices_BindsMicrosoftClientSecretCredentialFromConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:Microsoft:Credential:CredentialType"] = nameof(ClientSecretCredential),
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
    }
}
