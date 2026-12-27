using Microsoft.Extensions.Configuration.Json;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Configuration;

public sealed class ConfigurationBuilderExtensionsTests
{
    [Fact]
    public void AddJsonResource_LoadsEmbeddedResourceFromMarkerAssembly()
    {
        var configuration = new ConfigurationManager();

        configuration.AddJsonResource<AIAgentFactory>("agents.json");

        Assert.Equal("assistant", configuration["Agents:0:Key"]);
    }

    [Fact]
    public void AddJsonFile_InsertsAtRequestedPosition()
    {
        string firstPath = Path.GetTempFileName();
        string secondPath = Path.GetTempFileName();

        try
        {
            File.WriteAllText(firstPath, """ { "Value": "first" } """);
            File.WriteAllText(secondPath, """ { "Value": "second" } """);

            var configuration = new ConfigurationManager();
            configuration.AddJsonFile(firstPath, position: 0);
            configuration.AddJsonFile(secondPath, position: 0);

            Assert.Equal("first", configuration["Value"]);
        }
        finally
        {
            File.Delete(firstPath);
            File.Delete(secondPath);
        }
    }

    [Fact]
    public void AddEvelynSettings_LoadsExplicitSettingsBeforeEnvironmentVariables()
    {
        string firstPath = Path.GetTempFileName();
        string secondPath = Path.GetTempFileName();

        try
        {
            File.WriteAllText(firstPath, """ { "Value": "first" } """);
            File.WriteAllText(secondPath, """ { "Value": "second", "Setting": "explicit" } """);

            const string environmentVariableName = "EVELYN_CONFIGURATION_TEST_Value";
            Environment.SetEnvironmentVariable(environmentVariableName, "environment");

            try
            {
                var configuration = new ConfigurationManager();
                configuration.AddEnvironmentVariables("DOTNET_");
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Setting"] = "local" });
                configuration.AddEnvironmentVariables("EVELYN_CONFIGURATION_TEST_");
                configuration.AddEvelynSettings<ConfigurationBuilderExtensionsTests>(noDefaultSettings: true, noApplicationDataSettings: false,
                    [firstPath, secondPath], verboseSettings: false);

                Assert.Equal("explicit", configuration["Setting"]);
                Assert.Equal("environment", configuration["Value"]);
            }
            finally
            {
                Environment.SetEnvironmentVariable(environmentVariableName, null);
            }
        }
        finally
        {
            File.Delete(firstPath);
            File.Delete(secondPath);
        }
    }

    [Fact]
    public void AddEvelynSettings_UsesApplicationDataOnlyWithoutExplicitSettings()
    {
        string applicationDataSettingsPath = Path.Combine(EvelynSection.DefaultDataDirectory, "appsettings.json");
        string explicitSettingsPath = Path.GetTempFileName();

        try
        {
            File.WriteAllText(explicitSettingsPath, "{}");

            var fallbackConfiguration = new ConfigurationManager();
            fallbackConfiguration.AddEvelynSettings<ConfigurationBuilderExtensionsTests>(noDefaultSettings: true, noApplicationDataSettings: false, [], verboseSettings: false);

            var explicitConfiguration = new ConfigurationManager();
            explicitConfiguration.AddEvelynSettings<ConfigurationBuilderExtensionsTests>(noDefaultSettings: true, noApplicationDataSettings: false,
                [explicitSettingsPath], verboseSettings: false);

            Assert.Contains(fallbackConfiguration.Sources.OfType<JsonConfigurationSource>(), source => IsPath(source, applicationDataSettingsPath));
            Assert.DoesNotContain(explicitConfiguration.Sources.OfType<JsonConfigurationSource>(), source => IsPath(source, applicationDataSettingsPath));
        }
        finally
        {
            File.Delete(explicitSettingsPath);
        }
    }

    private static bool IsPath(JsonConfigurationSource source, string path)
    {
        return string.Equals(source.FileProvider?.GetFileInfo(source.Path!).PhysicalPath, path, StringComparison.OrdinalIgnoreCase);
    }
}
