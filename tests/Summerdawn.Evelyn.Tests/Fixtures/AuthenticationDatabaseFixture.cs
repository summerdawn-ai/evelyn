using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Tests;

internal sealed class AuthenticationDatabaseFixture : DatabaseFixtureBase, IDbContextFactory<EvelynAppDbContext>, IDisposable
{
    private readonly DbContextOptions<EvelynAppDbContext> options;

    public AuthenticationDatabaseFixture()
        : base(CreateDirectory("evelyn-auth-test"))
    {
        string path = Path.Combine(DirectoryPath, "app.db");
        ManifestSqlRunner.CreateAsync(path, "Summerdawn.Evelyn.Database.App").GetAwaiter().GetResult();
        options = new DbContextOptionsBuilder<EvelynAppDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
    }

    public EvelynAppDbContext CreateDbContext() => new(options);

    public async Task<CredentialEntity?> ReadAsync()
    {
        await using var context = CreateDbContext();
        return await context.Credentials.SingleOrDefaultAsync();
    }

    public void Dispose() => base.DisposeAsync().GetAwaiter().GetResult();
}
