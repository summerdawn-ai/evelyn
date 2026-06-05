using System.Text;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Ingest;

internal static class IngestPaths
{
    public static string DefaultLocalAppDataRoot =>
        EvelynOptions.DefaultDataDirectory;

    public static string SanitizePathSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(value.Length);

        foreach (char character in value)
        {
            builder.Append(invalid.Contains(character) ? '_' : character);
        }

        return builder.ToString();
    }
}
