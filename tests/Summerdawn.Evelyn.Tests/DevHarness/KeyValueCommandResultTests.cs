using System.Text.Json;

using Summerdawn.Evelyn.DevHarness;

namespace Summerdawn.Evelyn.Tests.DevHarness;

public sealed class KeyValueCommandResultTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    [Fact]
    public void ToDisplayLines_WithEntries_ProducesKeyEqualsValueLines()
    {
        var result = new KeyValueCommandResult(new Dictionary<string, object?>
        {
            ["contacts_total"] = 42,
            ["interactions_total"] = 7,
        });

        var lines = result.ToDisplayLines().ToList();

        Assert.Equal(["contacts_total=42", "interactions_total=7"], lines);
    }

    [Fact]
    public void ToDisplayLines_WithEmptyDictionary_ProducesNoLines()
    {
        var result = new KeyValueCommandResult(new Dictionary<string, object?>());

        Assert.Empty(result.ToDisplayLines());
    }

    [Fact]
    public void ToJsonString_WithEntries_ProducesJsonObject()
    {
        var result = new KeyValueCommandResult(new Dictionary<string, object?>
        {
            ["processed"] = 10,
            ["errors"] = 0,
        });

        string json = result.ToJsonString(JsonOptions);
        using var doc = JsonDocument.Parse(json);

        Assert.Equal(10, doc.RootElement.GetProperty("processed").GetInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("errors").GetInt32());
    }

    [Fact]
    public void ToJsonString_WithNullValue_IncludesNullInOutput()
    {
        var result = new KeyValueCommandResult(new Dictionary<string, object?>
        {
            ["answer"] = null,
        });

        string json = result.ToJsonString(JsonOptions);
        using var doc = JsonDocument.Parse(json);

        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("answer").ValueKind);
    }

    [Fact]
    public void ToDictionary_ReturnsSuppliedValues()
    {
        var values = new Dictionary<string, object?> { ["k"] = "v" };
        var result = new KeyValueCommandResult(values);

        Assert.Same(values, result.ToDictionary());
    }
}
