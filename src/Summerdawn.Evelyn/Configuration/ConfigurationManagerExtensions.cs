using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Provides extension methods for <see cref="ConfigurationManager"/>.
/// </summary>
public static class ConfigurationManagerExtensions
{
    /// <summary>
    /// Adds an embedded JSON resource to the configuration pipeline.
    /// </summary>
    /// <typeparam name="TMarker">
    /// The marker type that identifies the resource assembly and namespace.
    /// </typeparam>
    /// <param name="configurationManager">
    /// The configuration manager to update.
    /// </param>
    /// <param name="resourceName">
    /// The embedded resource file name.
    /// </param>
    /// <param name="position">
    /// The optional insertion index.
    /// </param>
    /// <returns>
    /// The same configuration manager.
    /// </returns>
    public static ConfigurationManager AddJsonResource<TMarker>(
        this ConfigurationManager configurationManager, string resourceName, int? position = null)
    {
        var assembly = typeof(TMarker).Assembly;
        string resourceNamespace = typeof(TMarker).Namespace ?? assembly.GetName().Name ?? string.Empty;

        using var resourceStream = assembly.GetManifestResourceStream($"{resourceNamespace}.{resourceName}")
            ?? throw new ArgumentException($"Resource '{resourceName}' not found in assembly.");

        // Copy to MemoryStream for configuration system use.
        // NOTE: ConfigurationManager may dispose and then reload inserted stream sources.
        // Use NeverClosingMemoryStream so the embedded JSON source survives later source insertion.
        var memoryStream = new NeverClosingMemoryStream();
        resourceStream.CopyTo(memoryStream);
        memoryStream.Position = 0;

        var source = new JsonStreamConfigurationSource
        {
            Stream = memoryStream,
        };

        if (position.HasValue)
        {
            configurationManager.Sources.Insert(position.Value, source);
        }
        else
        {
            configurationManager.Sources.Add(source);
        }

        return configurationManager;
    }

    /// <summary>
    /// Adds a JSON file to the configuration pipeline.
    /// </summary>
    /// <param name="configurationManager">
    /// The configuration manager to update.
    /// </param>
    /// <param name="path">
    /// The JSON file path.
    /// </param>
    /// <param name="optional">
    /// Whether the file is optional.
    /// </param>
    /// <param name="position">
    /// The optional insertion index.
    /// </param>
    /// <returns>
    /// The same configuration manager.
    /// </returns>
    public static ConfigurationManager AddJsonFile(
        this ConfigurationManager configurationManager, string path, bool optional = false, int? position = null)
    {
        var source = new JsonConfigurationSource
        {
            Path = path,
            Optional = optional,
            ReloadOnChange = false,
        };

        source.ResolveFileProvider();

        if (position.HasValue)
        {
            configurationManager.Sources.Insert(position.Value, source);
        }
        else
        {
            configurationManager.Sources.Add(source);
        }

        return configurationManager;
    }

    /// <summary>
    /// Adds JSON files to the configuration pipeline.
    /// </summary>
    /// <param name="configurationManager">
    /// The configuration manager to update.
    /// </param>
    /// <param name="paths">
    /// The JSON file paths.
    /// </param>
    /// <returns>
    /// The same configuration manager.
    /// </returns>
    public static ConfigurationManager AddJsonFiles(
        this ConfigurationManager configurationManager, IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            configurationManager.AddJsonFile(path, optional: false);
        }

        return configurationManager;
    }
    private sealed class NeverClosingMemoryStream : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            Seek(0, SeekOrigin.Begin);
        }

        public override ValueTask DisposeAsync()
        {
            Seek(0, SeekOrigin.Begin);
            return default;
        }
    }
}
