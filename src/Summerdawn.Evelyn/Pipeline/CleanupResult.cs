namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Represents the outcome of cleaning one raw resource.
/// </summary>
/// <param name="SourceCount">The number of records observed before the write transaction.</param>
/// <param name="DeletedCount">The number of records actually deleted.</param>
public sealed record CleanupResult(int SourceCount, int DeletedCount)
{
    /// <summary>
    /// Gets the number of observed records not deleted, including those replaced by a later import.
    /// </summary>
    public int RetainedCount => SourceCount - DeletedCount;
}
