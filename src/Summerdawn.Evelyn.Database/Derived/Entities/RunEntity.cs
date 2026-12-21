using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents the outcome of one conversion or refinement run.
/// </summary>
[Table("Run")]
public sealed class RunEntity
{
    /// <summary>
    /// Gets or sets the run identifier.
    /// </summary>
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("D");

    /// <summary>
    /// Gets or sets the pipeline operation.
    /// </summary>
    public required string Operation { get; set; }

    /// <summary>
    /// Gets or sets the source table or refinement processor name.
    /// </summary>
    public required string Type { get; set; }

    /// <summary>
    /// Gets or sets the terminal state.
    /// </summary>
    public required string State { get; set; }

    /// <summary>
    /// Gets or sets the serialized stage summary.
    /// </summary>
    public required string DetailsJson { get; set; }

    /// <summary>
    /// Gets or sets the sanitized failure details, if any.
    /// </summary>
    public string? LastErrorResponseJson { get; set; }

    /// <summary>
    /// Gets or sets the UTC time when the stage started.
    /// </summary>
    public required DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time when the stage finished.
    /// </summary>
    public required DateTime UpdatedAtUtc { get; set; }
}
