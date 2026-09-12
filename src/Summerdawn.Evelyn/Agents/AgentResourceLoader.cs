using System.Reflection;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Loads agent configuration, instructions, and tool descriptions embedded in the core assembly.
/// </summary>
internal static class AgentResourceLoader
{
    private static readonly Assembly ThisAssembly = typeof(AgentResourceLoader).Assembly;
    private const string ResourceNamespace = "Summerdawn.Evelyn.Agents";

    /// <summary>
    /// Loads an embedded agent resource using its path relative to the <c>Agents</c> directory.
    /// </summary>
    internal static string Load(string relativePath)
    {
        string resourceName = $"{ResourceNamespace}.{relativePath.Replace('/', '.').Replace('\\', '.')}";
        using var stream = ThisAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{resourceName}' not found. " +
                $"Available resources: {string.Join(", ", ThisAssembly.GetManifestResourceNames())}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
