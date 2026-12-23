namespace Summerdawn.Evelyn.Pipeline.Import;

/// <summary>
/// Specifies the persisted state of a direct raw-import run.
/// </summary>
public enum ImportRunState
{
    /// <summary>
    /// Specifies that the run is currently processing pages.
    /// </summary>
    Running,

    /// <summary>
    /// Specifies that the run processed all available pages successfully.
    /// </summary>
    Completed,

    /// <summary>
    /// Specifies that the run stopped because of a page or response fault.
    /// </summary>
    Faulted,

    /// <summary>
    /// Specifies that the run stopped unexpectedly, e.g. because of a restart.
    /// </summary>
    Interrupted,
}
