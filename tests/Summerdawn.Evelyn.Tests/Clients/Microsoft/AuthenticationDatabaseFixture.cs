using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Tests.Clients.Microsoft;

internal sealed class AuthenticationDatabaseFixture : IDbContextFactory<EvelynAppDbContext>, IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"evelyn-auth-test-{Guid.NewGuid():N}");
    private readonly DbContextOptions<EvelynAppDbContext> options;

    public AuthenticationDatabaseFixture()
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "app.db");
        ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.App").GetAwaiter().GetResult();
        options = new DbContextOptionsBuilder<EvelynAppDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
    }

    public EvelynAppDbContext CreateDbContext() => new(options);

    public async Task<CredentialEntity?> ReadAsync()
    {
        await using var context = CreateDbContext();
        return await context.Credentials.SingleOrDefaultAsync();
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
