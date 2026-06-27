namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Specifies how a direct import worker initializes provider pagination state.
/// </summary>
public enum DirectImportMode
{
    /// <summary>
    /// Specifies a full import from the beginning of the provider resource.
    /// </summary>
    Full,

    /// <summary>
    /// Specifies an incremental import from a prior timestamp or completed run baseline.
    /// </summary>
    Incremental,

    /// <summary>
    /// Specifies a resume import from an existing run payload.
    /// </summary>
    Resume,
}
