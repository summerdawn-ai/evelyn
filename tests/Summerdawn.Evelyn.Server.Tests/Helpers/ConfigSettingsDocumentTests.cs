using System.Text.Json.Nodes;

namespace Summerdawn.Evelyn.Server.Tests.Helpers;

public sealed class ConfigSettingsDocumentTests
{
    [Theory]
    [InlineData("Servers")]
    [InlineData("Providers")]
    public void Read_RequiredMissingEntry_ListsSiblingsAtRequestedPath(string collection)
    {
        var root = new JsonObject { [collection] = new JsonObject { ["Beta"] = new JsonObject(), ["Alpha"] = new JsonObject() } };
        var document = new ConfigSettingsDocument(root);

        var exception = Assert.Throws<CommandValidationException>(() => document.Read<Dictionary<string, string>>(true, collection, "Missing"));

        Assert.Equal($"Argument 'Missing' not valid. Must be one of:{Environment.NewLine}       'Alpha'{Environment.NewLine}       'Beta'", exception.Message);
    }

    [Fact]
    public void Add_ExistingEntry_ReportsArgumentNameAndPreservesDocument()
    {
        var root = new JsonObject { ["Providers"] = new JsonObject { ["Existing"] = new JsonObject { ["Value"] = "old" } } };
        var before = root.DeepClone();
        var document = new ConfigSettingsDocument(root);

        var exception = Assert.Throws<CommandValidationException>(() => document.Add(new JsonObject(), "Providers", "Existing"));

        Assert.Equal("Argument 'Existing' is invalid. Exists already.", exception.Message);
        Assert.True(JsonNode.DeepEquals(before, root));
    }

    [Fact]
    public void RedactSecrets_ReturnsRedactedCopyAndPreservesSourceAndNonSecretValues()
    {
        var source = JsonNode.Parse(
            """
            {
              "Name": "Example",
              "ApiKey": "api-key",
              "AccessToken": "access-token",
              "Credential": {
                "TenantId": "tenant",
                "ClientSecret": "secret"
              }
            }
            """);

        var original = source!.DeepClone();

        AssertJsonEqual(
            """
            {
              "Name": "Example",
              "ApiKey": "***",
              "AccessToken": "***",
              "Credential": "***"
            }
            """,
            Compact(ConfigSettingsDocument.RedactSecrets(source)));
        Assert.True(JsonNode.DeepEquals(original, source));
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

        var redacted = ConfigSettingsDocument.RedactSecrets(source).AsObject();

        Assert.Equal("***", redacted[propertyName]?.GetValue<string>());
        Assert.Equal("secret", source[propertyName]!.GetValue<string>());
    }

    private static string Compact(JsonNode? node) => node?.ToJsonString() ?? "null";
    private static void AssertJsonEqual(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), $"Expected JSON: {expected}\nActual JSON: {actual}");
}
