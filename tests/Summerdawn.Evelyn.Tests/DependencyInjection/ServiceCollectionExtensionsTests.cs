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
    public void AddEvelynServices_RegistersOpenAIClientWhenApiKeyIsConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Agents:ApiKey"] = "test-key",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<OpenAIClient>());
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

        var exception = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<TokenCredential>());
        Assert.Contains("Evelyn:Connectors:Microsoft:TenantId", exception.Message);
        Assert.Contains("Evelyn:Connectors:Microsoft:ClientId", exception.Message);
        Assert.Contains("Evelyn:Connectors:Microsoft:ClientSecret", exception.Message);
    }
}
