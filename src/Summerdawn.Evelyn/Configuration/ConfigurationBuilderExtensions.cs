using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Provides extension methods for <see cref="IConfigurationBuilder"/>.
/// </summary>
public static class ConfigurationBuilderExtensions
{
    /// <summary>
    /// Adds Evelyn settings from embedded defaults, application data, and specified settings files.
    /// </summary>
    /// <typeparam name="TMarker">
    /// The marker type that identifies the assembly containing the embedded settings resources.
    /// </typeparam>
    /// <param name="configurationBuilder">The configuration builder to update.</param>
    /// <param name="noDefaultSettings">Whether to skip loading embedded default settings.</param>
    /// <param name="noApplicationDataSettings">Whether to skip loading settings from the application data directory.</param>
    /// <param name="settingsFileNames">The settings file paths to load.</param>
    /// <param name="verboseSettings">Whether to load embedded verbose logging settings last.</param>
    /// <returns>The same configuration builder so additional sources can be chained.</returns>
    public static IConfigurationBuilder AddEvelynSettings<TMarker>(this IConfigurationBuilder configurationBuilder, bool noDefaultSettings, bool noApplicationDataSettings, IEnumerable<string> settingsFileNames, bool verboseSettings)
    {
        if (!noDefaultSettings)
        {
            configurationBuilder.AddJsonResource<TMarker>("appsettings.Default.json", position: 0);
        }

        if (!noApplicationDataSettings)
        {
            // Host builders already add environment variables; keep application data below that source.
            int environmentVariablesPosition = configurationBuilder.Sources
            .ToList()
            .FindIndex(source => source.GetType().Name == "EnvironmentVariablesConfigurationSource");
            if (environmentVariablesPosition < 0)
            {
                environmentVariablesPosition = configurationBuilder.Sources.Count;
            }
            configurationBuilder.AddJsonFile(Path.Combine(EvelynOptions.DefaultDataDirectory, "appsettings.json"), optional: true, position: environmentVariablesPosition);
        }

        configurationBuilder.AddJsonFiles(settingsFileNames);

        if (verboseSettings)
        {
            configurationBuilder.AddJsonResource<TMarker>("appsettings.Verbose.json");
        }

        return configurationBuilder;
    }

    /// <summary>
    /// Adds an embedded JSON resource to the configuration pipeline.
    /// </summary>
    /// <typeparam name="TMarker">
    /// The marker type that identifies the resource assembly and namespace.
    /// </typeparam>
    /// <param name="configurationBuilder">The configuration builder to update.</param>
    /// <param name="resourceName">The embedded resource file name.</param>
    /// <param name="position">The optional insertion index.</param>
    /// <returns>The same configuration builder so additional sources can be chained.</returns>
    public static IConfigurationBuilder AddJsonResource<TMarker>(this IConfigurationBuilder configurationBuilder, string resourceName, int? position = null)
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
            configurationBuilder.Sources.Insert(position.Value, source);
        }
        else
        {
            configurationBuilder.Sources.Add(source);
        }

        return configurationBuilder;
    }

    /// <summary>
    /// Adds a JSON file to the configuration pipeline.
    /// </summary>
    /// <param name="configurationBuilder">The configuration builder to update.</param>
    /// <param name="path">The JSON file path.</param>
    /// <param name="optional">Whether the file is optional.</param>
    /// <param name="position">The optional insertion index.</param>
    /// <returns>The same configuration builder so additional sources can be chained.</returns>
    public static IConfigurationBuilder AddJsonFile(this IConfigurationBuilder configurationBuilder, string path, bool optional = false, int? position = null)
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
            configurationBuilder.Sources.Insert(position.Value, source);
        }
        else
        {
            configurationBuilder.Sources.Add(source);
        }

        return configurationBuilder;
    }

    /// <summary>
    /// Adds JSON files to the configuration pipeline.
    /// </summary>
    /// <param name="configurationBuilder">The configuration builder to update.</param>
    /// <param name="paths">The JSON file paths.</param>
    /// <returns>The same configuration builder so additional sources can be chained.</returns>
    public static IConfigurationBuilder AddJsonFiles(this IConfigurationBuilder configurationBuilder, IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            configurationBuilder.AddJsonFile(path, optional: false);
        }

        return configurationBuilder;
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
