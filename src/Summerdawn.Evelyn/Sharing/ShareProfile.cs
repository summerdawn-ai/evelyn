namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Represents the approved sharing profile of the caller that a share request is running for.
/// </summary>
/// <param name="ShareId">The identifier of the share grant.</param>
/// <param name="Name">The friendly name of the share.</param>
/// <param name="PolicyText">The approved human-readable policy text.</param>
/// <param name="AllowedTables">The derived database tables and views the share may read.</param>
public sealed record ShareProfile(string ShareId, string Name, string PolicyText, IReadOnlyList<string> AllowedTables)
{
    /// <summary>
    /// Determines whether the share is allowed to read the specified table or view.
    /// </summary>
    /// <param name="tableName">The table or view name referenced by a query.</param>
    /// <returns><see langword="true"/> when the table is part of the approved share; otherwise <see langword="false"/>.</returns>
    public bool AllowsTable(string tableName) =>
        AllowedTables.Any(allowed => string.Equals(allowed, tableName, StringComparison.OrdinalIgnoreCase));
}
