using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Formats the status command results for console output.
/// </summary>
internal static class ResultFormatter
{
    internal static IReadOnlyList<string> Format(AdminStatusResults results) =>
        [
            FormatDatabaseSection("raw", results.RawTables),
            FormatDatabaseSection("derived", results.DerivedTables),
            FormatDatabaseSection("shared", results.SharedTables),
            FormatTasksSection(results),
        ];

    private static string FormatDatabaseSection(string label, IReadOnlyDictionary<string, int> values) =>
        values.Count == 0
            ? $"{label}:"
            : $"{(label + ":").PadRight(8)} {FormatEntries(values)}";

    private static string FormatTasksSection(AdminStatusResults results) =>
        $"{("tasks:").PadRight(8)} {string.Join(", ", new[]
        {
            ("enrich-interactions", results.InteractionsNeedingEnrichment),
            ("enrich-contacts", results.ContactsNeedingEnrichment),
            ("deduplicate-contacts", results.ContactIdentitiesNeedingDeduplication),
            ("rollup-contacts", results.ContactsNeedingRollup),
        }.Select(item => $"{item.Item1}={item.Item2}"))}";

    private static string FormatEntries(IReadOnlyDictionary<string, int> values) =>
        string.Join(", ", values.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(item => $"{item.Key}={item.Value}"));
}
