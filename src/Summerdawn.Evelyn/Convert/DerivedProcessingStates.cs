namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Defines the workflow state labels used by the first-pass conversion actors.
/// </summary>
public static class DerivedProcessingStates
{
    /// <summary>
    /// Identifies contacts that were created during conversion but are not yet finalized.
    /// </summary>
    public const string Provisional = "Provisional";

    /// <summary>
    /// Identifies interactions that were converted but are not yet query-ready.
    /// </summary>
    public const string Collated = "Collated";
}
