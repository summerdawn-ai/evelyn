using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Represents the result of a status command, holding a nested per-database and per-task snapshot.
/// </summary>
internal sealed class StatusCommandResult(AdminStatusResults results, DateTimeOffset timestamp) : CommandResultBase
{
    /// <inheritdoc />
    internal override IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>
    {
        ["raw"] = results.RawTables,
        ["derived"] = results.DerivedTables,
        ["shared"] = results.SharedTables,
        ["tasks"] = new Dictionary<string, int>
        {
            ["enrich-interactions"] = results.InteractionsNeedingEnrichment,
            ["enrich-contacts"] = results.ContactsNeedingEnrichment,
            ["deduplicate-contacts"] = results.ContactIdentitiesNeedingDeduplication,
            ["rollup-contacts"] = results.ContactsNeedingRollup,
        },
        ["per"] = timestamp,
    };

    /// <summary>
    /// Returns the status display lines using the same formatting as the interactive status view,
    /// excluding the Ctrl+C prompt that only appears in refresh mode.
    /// </summary>
    internal override IEnumerable<string> ToDisplayLines() =>
        ConsoleHelper.FormatStatusLines(results, timestamp, refreshSeconds: null);
}
