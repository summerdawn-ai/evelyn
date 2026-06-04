using Microsoft.Extensions.Configuration;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Configuration;

public sealed class ConfigurationManagerExtensionsTests
{
    [Fact]
    public void AddJsonResource_LoadsEmbeddedResourceFromMarkerAssembly()
    {
        var configuration = new ConfigurationManager();

        configuration.AddJsonResource<AIAgentFactory>("agents.json");

        Assert.Equal("query", configuration["Agents:0:Key"]);
    }

    [Fact]
    public void AddJsonFile_InsertsAtRequestedPosition()
    {
        string firstPath = Path.GetTempFileName();
        string secondPath = Path.GetTempFileName();

        try
        {
            File.WriteAllText(firstPath, """
            {
              "Value": "first"
            }
            """);
            File.WriteAllText(secondPath, """
            {
              "Value": "second"
            }
            """);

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
}
