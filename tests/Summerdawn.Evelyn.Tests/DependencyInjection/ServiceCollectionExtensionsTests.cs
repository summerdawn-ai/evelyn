using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.DependencyInjection;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddEvelynServices_DoesNotRegisterApifyClientWhenLinkedInProfileConnectorBaseUrlIsMissing()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:LinkedInProfile:Provider"] = "Apify",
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
    public void AddEvelynServices_RegistersApifyClientWhenLinkedInProfileConnectorBaseUrlIsConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Evelyn:Connectors:LinkedInProfile:Provider"] = "Apify",
                    ["Evelyn:Connectors:LinkedInProfile:Apify:BaseUrl"] = "https://api.apify.com/v2/actors/harvestapi~linkedin-profile-scraper",
                    ["Evelyn:Connectors:LinkedInProfile:Apify:ApiKey"] = "test-key",
                })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEvelynServices(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<ApifyLinkedInProfileClient>());
        Assert.IsType<CachingLinkedInProfileClient>(provider.GetRequiredService<ILinkedInProfileClient>());
    }
}
