using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Reads typed settings and replaces entries within a single JSON configuration document.
/// </summary>
internal sealed class ConfigSettingsDocument(JsonObject root)
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Loads the target file without merging runtime defaults or environment overrides.
    /// </summary>
    internal static async Task<ConfigSettingsDocument> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return new(new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true }));
        }

        await using var stream = File.OpenRead(path);
        var document = await JsonNode.ParseAsync(stream, new JsonNodeOptions { PropertyNameCaseInsensitive = true },
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }, cancellationToken);
        return new(document!.AsObject());
    }

    /// <summary>
    /// Reads a typed entry, optionally requiring it to exist in the target file.
    /// </summary>
    internal T Read<T>(bool required, params string[] path) where T : class, new()
    {
        var node = Find(path);
        if (node is null)
        {
            return required ? throw MissingEntry(path) : new T();
        }

        return node.Deserialize<T>(JsonOptions)!;
    }

    /// <summary>
    /// Reads the stored provider type before applying any requested type change.
    /// </summary>
    internal (IAgentProviderDefinition Provider, string[] Tools) ReadProvider(string name)
    {
        string[] path = ["Evelyn", "Agents", "Providers", name];
        var node = Find(path) ?? throw MissingEntry(path);
        IAgentProviderDefinition provider = node["Type"]?.Deserialize<AgentProviderType>(JsonOptions) switch
        {
            AgentProviderType.Chat => node.Deserialize<ChatProviderDefinition>(JsonOptions)!,
            AgentProviderType.Responses => node.Deserialize<ResponsesProviderDefinition>(JsonOptions)!,
            AgentProviderType.FoundryProject => node.Deserialize<FoundryProjectProviderDefinition>(JsonOptions)!,
            _ => throw new CommandValidationException($"Provider '{name}' has a missing or unsupported type."),
        };

        // Preserve unsupported tools in a hand-edited Chat entry until the caller explicitly clears them.
        string[] tools = provider is ChatProviderDefinition ? node["Tools"]?.Deserialize<string[]>(JsonOptions) ?? [] : provider.Tools;
        return (provider, tools);
    }

    /// <summary>
    /// Serializes a complete typed entry while preserving unrelated document sections.
    /// </summary>
    internal void Set<T>(T value, bool add, params string[] path)
    {
        if (add && Find(path) is not null)
        {
            throw new CommandValidationException($"Argument '{path[^1]}' is invalid. Exists already.");
        }

        var node = JsonSerializer.SerializeToNode(value, JsonOptions)!;
        // Empty optional subsections should restore inherited settings rather than persist an empty override.
        RemoveEmptyObjects(node);
        Parent(path)[path[^1]] = node;
    }

    /// <summary>
    /// Serializes a complete typed entry while preserving unrelated document sections.
    /// </summary>
    internal void Add<T>(T value, params string[] path) => Set(value, true, path);

    /// <summary>
    /// Replaces a persisted entry after the caller has validated the target.
    /// </summary>
    internal void Update<T>(T value, params string[] path) => Set(value, false, path);

    /// <summary>
    /// Removes a persisted entry, reporting a missing target as a validation error.
    /// </summary>
    internal void Remove(params string[] path)
    {
        if (Find(path) is null)
        {
            throw MissingEntry(path);
        }

        Parent(path).Remove(path[^1]);
    }

    /// <summary>
    /// Lists the entry names at a persisted collection path.
    /// </summary>
    internal string[] Names(params string[] path) => Find(path)?.AsObject().Select(entry => entry.Key).ToArray() ?? [];

    /// <summary>
    /// Reports a missing name using the available siblings at the requested path.
    /// </summary>
    private CommandValidationException MissingEntry(string[] path)
    {
        string[] names = Names(path[..^1]);
        string choices = string.Join(Environment.NewLine, names.Order(StringComparer.OrdinalIgnoreCase).Select(name => $"       '{name}'"));
        return new(names.Length == 0 ? $"Argument '{path[^1]}' not valid. No entries are configured."
            : $"Argument '{path[^1]}' not valid. Must be one of:{Environment.NewLine}{choices}");
    }

    /// <summary>
    /// Formats one persisted section, optionally concealing credential values.
    /// </summary>
    internal string Format(bool redactSecrets, params string[] path)
    {
        var node = Find(path);
        return (redactSecrets ? RedactSecrets(node) : node?.DeepClone() ?? new JsonObject()).ToJsonString(JsonOptions);
    }

    /// <summary>
    /// Saves through a temporary sibling file; successful writes discard JSON comments.
    /// </summary>
    internal async Task SaveAsync(string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, root.ToJsonString(JsonOptions), cancellationToken);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private JsonNode? Find(string[] path)
    {
        JsonNode? current = root;
        foreach (string part in path)
        {
            if (current is null)
            {
                return null;
            }

            current = current.AsObject()[part];
        }

        return current;
    }

    private JsonObject Parent(string[] path)
    {
        var current = root;
        foreach (string part in path[..^1])
        {
            if (current[part] is null)
            {
                current[part] = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
            }

            current = current[part]!.AsObject();
        }

        return current;
    }

    /// <summary>
    /// Preserves omitted overrides while serializing only supported, populated settings.
    /// </summary>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            // Runtime initializers are fallbacks, not persisted overrides. Preserve omission when reading a subsection.
            if (type.Type == typeof(MicrosoftConnectorSection))
            {
                type.OnDeserializing = value => ((MicrosoftConnectorSection)value).Credential = null!;
            }

            foreach (var property in type.Properties)
            {
                property.ShouldSerialize = (_, value) => value switch
                {
                    null => false,
                    string text => text.Length > 0,
                    ICollection collection => collection.Count > 0,
                    _ => true,
                };
            }
        });
        return new JsonSerializerOptions
        {
            Converters = { new JsonStringEnumConverter() },
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            TypeInfoResolver = resolver,
        };
    }

    /// <summary>
    /// Removes empty optional subsections from a newly serialized entry.
    /// </summary>
    private static void RemoveEmptyObjects(JsonNode node)
    {
        if (node is not JsonObject obj)
        {
            return;
        }

        foreach (var (key, child) in obj.ToArray())
        {
            if (child is not null)
            {
                RemoveEmptyObjects(child);
                if (child is JsonObject { Count: 0 })
                {
                    obj.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// Copies a settings value with credential values redacted for display.
    /// </summary>
    internal static JsonNode RedactSecrets(JsonNode? node)
    {
        var clone = node?.DeepClone() ?? new JsonObject();
        RedactNode(clone);
        return clone;
    }

    private static void RedactNode(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (var (key, child) in obj.ToArray())
            {
                if (key.Equals("ApiKey", StringComparison.OrdinalIgnoreCase) || key.Equals("AccessToken", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Credential", StringComparison.OrdinalIgnoreCase))
                {
                    obj[key] = "***";
                }
                else if (child is not null)
                {
                    RedactNode(child);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array.OfType<JsonNode>())
            {
                RedactNode(child);
            }
        }
    }
}
