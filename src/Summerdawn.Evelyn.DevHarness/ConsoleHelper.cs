using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.DevHarness;

internal static class ConsoleHelper
{
    internal static IReadOnlyList<string> FormatStatusLines(AdminStatusResults results, DateTimeOffset timestamp, int? refreshSeconds)
    {
        var lines = new List<string>
        {
            FormatDatabaseSection("raw", results.RawTables),
            FormatDatabaseSection("derived", results.DerivedTables),
            FormatDatabaseSection("shared", results.SharedTables),
            FormatTasksSection(results),
            $"per:     {timestamp:O}",
        };

        if (refreshSeconds is not null)
        {
            lines.Add("Press Ctrl+C to exit");
        }

        return lines;
    }

    internal static void WriteKeyValue(string key, object? value) => Console.WriteLine($"{key}={value}");

    internal static void WriteStats(IReadOnlyDictionary<string, int> stats) => WriteStats(stats, string.Empty);

    internal static void WriteStats(IReadOnlyDictionary<string, int> stats, string prefix)
    {
        foreach (var (key, value) in stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            WriteKeyValue(string.IsNullOrEmpty(prefix) ? key : $"{prefix}_{key}", value);
        }
    }

    internal static void WriteStatusLines(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            Console.WriteLine(line);
        }
    }

    internal static void RedrawStatusLines(IReadOnlyList<string> previousLines, IReadOnlyList<string> currentLines)
    {
        if (Console.IsOutputRedirected || previousLines.Count != currentLines.Count)
        {
            WriteStatusLines(currentLines);
            return;
        }

        Console.SetCursorPosition(0, Console.CursorTop - previousLines.Count);
        foreach (string line in currentLines)
        {
            ClearCurrentConsoleLine();
            Console.WriteLine(line);
        }
    }

    private static string FormatDatabaseSection(string label, IReadOnlyDictionary<string, int> values) =>
        values.Count == 0 ? $"{label}:" : $"{(label + ":").PadRight(8)} {FormatEntries(values)}";

    private static string FormatTasksSection(AdminStatusResults results) =>
        $"{("tasks:").PadRight(8)} {string.Join(", ", new[] { ("enrich-interactions", results.InteractionsNeedingEnrichment), ("enrich-contacts", results.ContactsNeedingEnrichment), ("deduplicate-contacts", results.ContactIdentitiesNeedingDeduplication), ("rollup-contacts", results.ContactsNeedingRollup) }.Select(item => $"{item.Item1}={item.Item2}"))}";

    private static string FormatEntries(IReadOnlyDictionary<string, int> values) =>
        string.Join(", ", values.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(item => $"{item.Key}={item.Value}"));

    private static void ClearCurrentConsoleLine()
    {
        Console.Write('\r');
        Console.Write(new string(' ', Math.Max(Console.BufferWidth - 1, 0)));
        Console.Write('\r');
    }
}
