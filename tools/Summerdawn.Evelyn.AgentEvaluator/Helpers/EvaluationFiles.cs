using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Summerdawn.Evelyn.AgentEvaluator;

internal static class EvaluationFiles
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // Accept comments in hand-written files while keeping generated evidence strict JSON.
    private static readonly JsonSerializerOptions Authored = new(Options)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static T ReadAuthored<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Authored) ?? throw new InvalidDataException($"Empty JSON in {path}.");

    public static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidDataException($"Empty JSON in {path}.");

    public static string RelativeTo(string file, string relative) =>
        Path.GetFullPath(relative, Path.GetDirectoryName(Path.GetFullPath(file))!);

    public static string Reference(string file)
    {
        // Keep repository-relative references for review and omit machine-specific directories for external files.
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Path.Exists(Path.Combine(folder.FullName, ".git")))
        {
            folder = folder.Parent;
        }
        string relative = folder is null ? Path.GetFileName(file) : Path.GetRelativePath(folder.FullName, file).Replace('\\', '/');
        return Path.IsPathRooted(relative) || relative.StartsWith("../", StringComparison.Ordinal) ? Path.GetFileName(file) : relative;
    }

    public static string Timestamp() => DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'");

    public static string NewPath(string path, string kind)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var reservation = File.Open(path, FileMode.CreateNew);
        Console.WriteLine($"{kind}: {path}");
        return path;
    }

    // A failed or interrupted provider call must not destroy earlier answers.
    public static void Save<T>(string path, T value)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
