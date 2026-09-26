namespace Summerdawn.Evelyn.Pipeline;

/// <summary>
/// Represents conversion counts for a selected source resource type.
/// </summary>
/// <param name="SourceCount">The number of raw source rows read, including individual messages for email and inbox.</param>
/// <param name="CreatedCount">The number of derived contacts, identities, or interactions created.</param>
/// <param name="UpdatedCount">The number of existing derived contacts, identities, or interactions updated.</param>
/// <param name="SkippedCount">The number of source contacts, connections, or events, or conversation windows, skipped during conversion.</param>
public sealed record ConversionResult(int SourceCount, int CreatedCount, int UpdatedCount, int SkippedCount);
