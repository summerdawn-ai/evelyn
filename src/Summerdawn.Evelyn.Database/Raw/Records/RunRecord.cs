using System.Globalization;

using Microsoft.Data.Sqlite;

namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one persisted pipeline run in the raw database.
/// </summary>
/// <param name="Id">The run identifier.</param>
/// <param name="Operation">The pipeline operation.</param>
/// <param name="Type">The source table name.</param>
/// <param name="State">The run state.</param>
/// <param name="DetailsJson">The provider-specific import checkpoint or cleanup counts.</param>
/// <param name="LastErrorResponseJson">The serialized last error response, when present.</param>
/// <param name="CreatedAtUtc">The UTC timestamp when the run started.</param>
/// <param name="UpdatedAtUtc">The UTC timestamp when the run was last updated.</param>
public sealed record RunRecord(Guid Id, string Operation, string Type, string State, string DetailsJson, string? LastErrorResponseJson,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc)
{
    internal static RunRecord Read(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5), ReadUtc(reader.GetString(6)), ReadUtc(reader.GetString(7)));

    private static DateTime ReadUtc(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
