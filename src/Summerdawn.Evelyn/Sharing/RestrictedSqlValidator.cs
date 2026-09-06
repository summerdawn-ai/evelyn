using System.Text.RegularExpressions;

namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Validates external share queries against the approved share profile before they return data.
/// </summary>
/// <remarks>
/// The statement-shape check only establishes that the query is a single read-only statement, so the database
/// can reliably be asked which tables it reads. The allowlist is then enforced against that answer rather than
/// against the statement text, because text matching can be defeated by comments, string literals, and join syntax.
/// </remarks>
internal static partial class RestrictedSqlValidator
{
    /// <summary>
    /// Throws when the statement is not a single read-only query.
    /// </summary>
    /// <param name="sql">The SQL statement proposed by the shared agent.</param>
    /// <param name="profile">The approved profile of the authenticated caller.</param>
    /// <exception cref="ArgumentException">The statement is not read-only or contains more than one statement.</exception>
    public static void ValidateStatementShape(string sql, ShareProfile profile)
    {
        if (!ReadOnlyStatementRegex().IsMatch(sql))
        {
            throw new ArgumentException($"Only single SELECT or WITH queries are allowed for share '{profile.Name}'.", nameof(sql));
        }

        // A trailing semicolon is harmless, but anything after it would be a second statement.
        int firstSemicolon = sql.IndexOf(';', StringComparison.Ordinal);
        if (firstSemicolon >= 0 && !string.IsNullOrWhiteSpace(sql[(firstSemicolon + 1)..]))
        {
            throw new ArgumentException($"Only one SQL statement per query is allowed for share '{profile.Name}'.", nameof(sql));
        }
    }

    /// <summary>
    /// Throws when the approved profile does not allow reading the specified table.
    /// </summary>
    /// <param name="tableName">A table that the compiled query would read.</param>
    /// <param name="profile">The approved profile of the authenticated caller.</param>
    /// <exception cref="ArgumentException">The table is outside the approved share.</exception>
    public static void EnsureTableAllowed(string tableName, ShareProfile profile)
    {
        if (profile.AllowsTable(tableName))
        {
            return;
        }

        // The friendly policy text travels with the refusal so the agent can explain the limit instead of surfacing a database error.
        throw new ArgumentException(
            $"Share '{profile.Name}' is not allowed to read '{tableName}'. Approved policy: {profile.PolicyText} " +
            $"Allowed tables: {string.Join(", ", profile.AllowedTables)}.");
    }

    [GeneratedRegex(@"^\s*(?:--[^\r\n]*\r?\n|/\*.*?\*/\s*)*(?:SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ReadOnlyStatementRegex();
}
