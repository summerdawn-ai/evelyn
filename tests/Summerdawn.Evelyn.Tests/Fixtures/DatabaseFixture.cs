namespace Summerdawn.Evelyn.Tests;

internal abstract class DatabaseFixtureBase(string directoryPath) : IAsyncDisposable
{
    public string DirectoryPath { get; } = directoryPath;

    public virtual ValueTask DisposeAsync()
    {
        try
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return ValueTask.CompletedTask;
    }

    protected static string CreateDirectory(string prefix) => Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}");
}
