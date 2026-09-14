using Summerdawn.Evelyn.Pipeline;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Formats and writes DevHarness status and key-value output.
/// </summary>
internal static class ConsoleHelper
{
    /// <summary>
    /// Formats database, task, and timestamp status lines for console output.
    /// </summary>
    /// <returns>The formatted status lines.</returns>
    internal static IReadOnlyList<string> FormatStatusLines(StatsResult results, DateTimeOffset timestamp, int? refreshSeconds)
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

    /// <summary>
    /// Writes one key-value pair to standard output.
    /// </summary>
    internal static void WriteKeyValue(string key, object? value) => Console.WriteLine($"{key}={value}");

    /// <summary>
    /// Writes statistics using their keys without a prefix.
    /// </summary>
    internal static void WriteStats(IReadOnlyDictionary<string, int> stats) => WriteStats(stats, string.Empty);

    /// <summary>
    /// Writes statistics using an optional key prefix.
    /// </summary>
    internal static void WriteStats(IReadOnlyDictionary<string, int> stats, string prefix)
    {
        foreach (var (key, value) in stats.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            WriteKeyValue(string.IsNullOrEmpty(prefix) ? key : $"{prefix}_{key}", value);
        }
    }

    /// <summary>
    /// Writes each supplied status line to standard output.
    /// </summary>
    internal static void WriteStatusLines(IEnumerable<string> lines)
    {
        foreach (string line in lines)
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// Redraws status lines in place when output is an interactive console.
    /// </summary>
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

    private static string FormatTasksSection(StatsResult results) =>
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
