using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Identifies the running build separately from the checkout used for an experiment.
/// </summary>
internal sealed record Provenance(DateTimeOffset CreatedUtc, string? Scenario = null, string? Build = null, string? AssemblyHash = null, string? Branch = null,
    string? Commit = null, bool? UncommittedChanges = null)
{
    public static Provenance Capture(string? scenario = null)
    {
        string? build = typeof(Provenance).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        string? root = Git("rev-parse --show-toplevel");
        // The executable may predate local edits or be copied from another checkout. Record its identity separately from Git.
        string assembly = typeof(Provenance).Assembly.Location;
        string? hash = File.Exists(assembly) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly))) : null;
        return new(DateTimeOffset.UtcNow, scenario, build, hash, root is null ? null : Git("branch --show-current"),
            root is null ? null : Git("rev-parse HEAD"), root is null ? null : Git("status --porcelain")?.Length > 0);
    }

    // Published builds can run outside a checkout or on machines without Git.
    private static string? Git(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = AppContext.BaseDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            var output = process.StandardOutput.ReadToEndAsync();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(5000))
            {
                process.Kill();
                return null;
            }
            return process.ExitCode == 0 ? output.GetAwaiter().GetResult().Trim() : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
