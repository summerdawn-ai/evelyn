using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace Summerdawn.Evelyn.DevHarness;

/// <summary>
/// Extension methods for <see cref="ConfigurationManager"/>.
/// </summary>
internal static class ConfigurationManagerExtensions
{
    private const string ResourceNamespace = "Summerdawn.Evelyn.DevHarness";

    /// <summary>
    /// Adds Evelyn dev harness settings from embedded defaults and any additional files.
    /// </summary>
    /// <param name="configurationManager">The configuration manager to add the sources to.</param>
    /// <param name="settingsFileNames">Array of additional settings file paths to load.</param>
    public static void AddEvelynHarnessSettings(
        this ConfigurationManager configurationManager, string[] settingsFileNames)
    {
        // Insert embedded appsettings.json at position 0 — lowest priority,
        // overridden by environment-specific files and --settings arguments.
        configurationManager.AddJsonResource("appsettings.json");

        // Load any user-specified settings files (e.g. --settings ./my-creds.json).
        configurationManager.AddJsonFiles(settingsFileNames);
    }

    /// <summary>
    /// Inserts an embedded JSON resource as the first (lowest-priority) configuration source.
    /// </summary>
    private static void AddJsonResource(this ConfigurationManager configurationManager, string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();

        using var resourceStream = assembly.GetManifestResourceStream($"{ResourceNamespace}.{resourceName}")
            ?? throw new ArgumentException($"Resource '{resourceName}' not found in assembly.");

        // Copy to MemoryStream for configuration system use.
        // NOTE: MemoryStream intentionally not disposed — JsonStreamConfigurationProvider takes ownership.
        var memoryStream = new MemoryStream();
        resourceStream.CopyTo(memoryStream);
        memoryStream.Position = 0;

        configurationManager.Sources.Insert(0, new JsonStreamConfigurationSource { Stream = memoryStream });
    }

    /// <summary>
    /// Adds the specified settings files as JSON configuration sources.
    /// </summary>
    private static void AddJsonFiles(this ConfigurationManager configurationManager, string[] paths)
    {
        foreach (string path in paths)
        {
            configurationManager.AddJsonFile(path, optional: false);
        }
    }
}
