namespace Summerdawn.Evelyn.Import;

/// <summary>
/// Specifies the persisted state of a direct raw-import run.
/// </summary>
public enum DirectImportRunState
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
}
