namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Reports an expected configuration command validation failure.
/// </summary>
internal sealed class CommandValidationException(string message) : Exception(message)
{
    /// <summary>
    /// Throws a CLI validation failure when the specified condition is true.
    /// </summary>
    internal static void ThrowIf(bool condition, string message)
    {
        if (condition)
        {
            throw new CommandValidationException(message);
        }
    }
}
