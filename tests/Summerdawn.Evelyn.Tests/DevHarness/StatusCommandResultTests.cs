using System.Text.Json;

using Summerdawn.Evelyn.DevHarness;
using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Tests.DevHarness;

public sealed class StatusCommandResultTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private static AdminStatusResults MakeResults(
        IReadOnlyDictionary<string, int>? rawTables = null,
        IReadOnlyDictionary<string, int>? derivedTables = null,
        IReadOnlyDictionary<string, int>? sharedTables = null,
        int enrichInteractions = 1,
        int enrichContacts = 2,
        int deduplicateContacts = 3,
        int attribution = 0,
        int rollupContacts = 4) =>
        new(
            rawTables ?? new Dictionary<string, int> { ["raw_table"] = 10 },
            derivedTables ?? new Dictionary<string, int> { ["derived_table"] = 20 },
            sharedTables ?? new Dictionary<string, int> { ["shared_table"] = 30 },
            enrichInteractions,
            enrichContacts,
            deduplicateContacts,
            attribution,
            rollupContacts);

    private static readonly DateTimeOffset FixedTimestamp =
        new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ToDisplayLines_ContainsDatabaseSections()
    {
        var result = new StatusCommandResult(MakeResults(), FixedTimestamp);

        var lines = result.ToDisplayLines().ToList();

        Assert.Contains(lines, l => l.StartsWith("raw:"));
        Assert.Contains(lines, l => l.StartsWith("derived:"));
        Assert.Contains(lines, l => l.StartsWith("shared:"));
        Assert.Contains(lines, l => l.StartsWith("tasks:"));
        Assert.Contains(lines, l => l.Contains("per:") && l.Contains("2026-01-15"));
    }

    [Fact]
    public void ToDisplayLines_DoesNotIncludeCtrlCPrompt()
    {
        var result = new StatusCommandResult(MakeResults(), FixedTimestamp);

        var lines = result.ToDisplayLines().ToList();

        Assert.DoesNotContain(lines, l => l.Contains("Ctrl+C"));
    }

    [Fact]
    public void ToDisplayLines_IncludesTaskCounts()
    {
        var result = new StatusCommandResult(MakeResults(
            enrichInteractions: 5, enrichContacts: 6, deduplicateContacts: 7, rollupContacts: 8), FixedTimestamp);

        string taskLine = result.ToDisplayLines().Single(l => l.StartsWith("tasks:"));

        Assert.Contains("enrich-interactions=5", taskLine);
        Assert.Contains("enrich-contacts=6", taskLine);
        Assert.Contains("deduplicate-contacts=7", taskLine);
        Assert.Contains("rollup-contacts=8", taskLine);
    }

    [Fact]
    public void ToDictionary_ContainsExpectedTopLevelKeys()
    {
        var result = new StatusCommandResult(MakeResults(), FixedTimestamp);

        var dict = result.ToDictionary();

        Assert.True(dict.ContainsKey("raw"));
        Assert.True(dict.ContainsKey("derived"));
        Assert.True(dict.ContainsKey("shared"));
        Assert.True(dict.ContainsKey("tasks"));
        Assert.True(dict.ContainsKey("per"));
    }

    [Fact]
    public void ToJsonString_ProducesNestedDatabaseObjects()
    {
        var result = new StatusCommandResult(
            MakeResults(rawTables: new Dictionary<string, int> { ["contacts"] = 5 }),
            FixedTimestamp);

        string json = result.ToJsonString(JsonOptions);
        using var doc = JsonDocument.Parse(json);

        Assert.Equal(5, doc.RootElement.GetProperty("raw").GetProperty("contacts").GetInt32());
    }

    [Fact]
    public void ToJsonString_ProducesNestedTasksObject()
    {
        var result = new StatusCommandResult(
            MakeResults(enrichInteractions: 11, enrichContacts: 22, deduplicateContacts: 33, rollupContacts: 44),
            FixedTimestamp);

        string json = result.ToJsonString(JsonOptions);
        using var doc = JsonDocument.Parse(json);

        var tasks = doc.RootElement.GetProperty("tasks");
        Assert.Equal(11, tasks.GetProperty("enrich-interactions").GetInt32());
        Assert.Equal(22, tasks.GetProperty("enrich-contacts").GetInt32());
        Assert.Equal(33, tasks.GetProperty("deduplicate-contacts").GetInt32());
        Assert.Equal(44, tasks.GetProperty("rollup-contacts").GetInt32());
    }

    [Fact]
    public void ToJsonString_DoesNotContainCtrlCPrompt()
    {
        var result = new StatusCommandResult(MakeResults(), FixedTimestamp);

        string json = result.ToJsonString(JsonOptions);

        Assert.DoesNotContain("Ctrl+C", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ToJsonString_IncludesPerTimestamp()
    {
        var result = new StatusCommandResult(MakeResults(), FixedTimestamp);

        string json = result.ToJsonString(JsonOptions);

        Assert.Contains("2026", json);
    }
}
