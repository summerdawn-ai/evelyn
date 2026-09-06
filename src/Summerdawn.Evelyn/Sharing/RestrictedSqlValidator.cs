using System.Text.RegularExpressions;

namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Validates external share queries against the approved share profile before they reach the database.
/// </summary>
/// <remarks>
/// This is the enforced boundary for the sharing proof of concept: the query must be a single read-only
/// statement and may only reference tables and views that the approved profile allows. The prompt and the
/// stored policy text explain the boundary, but they never define it.
/// </remarks>
internal static partial class RestrictedSqlValidator
{
    /// <summary>
    /// Throws when the statement is not a single read-only query over the tables the profile allows.
    /// </summary>
    /// <param name="sql">The SQL statement proposed by the shared agent.</param>
    /// <param name="profile">The approved profile of the authenticated caller.</param>
    /// <exception cref="ArgumentException">The statement is not read-only, contains multiple statements, or reads a table outside the share.</exception>
    public static void Validate(string sql, ShareProfile profile)
    {
        if (!ReadOnlyStatementRegex().IsMatch(sql))
        {
            throw new ArgumentException($"Only single SELECT or WITH queries are allowed for share '{profile.Name}'.", nameof(sql));
        }

        // A trailing semicolon is harmless, but anything after it would be a second statement.
        if (sql.Contains(';', StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(sql[(sql.IndexOf(';', StringComparison.Ordinal) + 1)..]))
        {
            throw new ArgumentException($"Only one SQL statement per query is allowed for share '{profile.Name}'.", nameof(sql));
        }

        // Common table expressions are query-local names rather than physical tables, so they never need an allowlist entry.
        var commonTableExpressions = CommonTableExpressionRegex().Matches(sql)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var match in TableReferenceRegex().Matches(sql).Cast<Match>())
        {
            string tableName = match.Groups[1].Value;
            if (commonTableExpressions.Contains(tableName) || profile.AllowsTable(tableName))
            {
                continue;
            }

            throw new ArgumentException(
                $"Share '{profile.Name}' is not allowed to read '{tableName}'. Approved policy: {profile.PolicyText} " +
                $"Allowed tables: {string.Join(", ", profile.AllowedTables)}.",
                nameof(sql));
        }
    }

    [GeneratedRegex(@"^\s*(?:--[^\r\n]*\r?\n|/\*.*?\*/\s*)*(?:SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ReadOnlyStatementRegex();

    [GeneratedRegex(@"\b(?:FROM|JOIN)\s+[""'\[]?([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase)]
    private static partial Regex TableReferenceRegex();

    [GeneratedRegex(@"[""'\[]?\b([A-Za-z_][A-Za-z0-9_]*)[""'\]]?\s+AS\s*\(", RegexOptions.IgnoreCase)]
    private static partial Regex CommonTableExpressionRegex();
}
