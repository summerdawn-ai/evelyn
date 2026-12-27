using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Security;

public sealed class CredentialStoreTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadAsync_SecretRetiredDuringRead_ResolvesCurrentReferenceOrLogout(bool logout)
    {
        using var database = new AuthenticationDatabaseFixture();
        var store = new CredentialStore(database);
        await using var context = database.CreateDbContext();
        var credential = CreateCredential();
        context.Credentials.Add(credential);
        await context.SaveChangesAsync();

        byte[] ReadSecret(CredentialEntity snapshot)
        {
            if (snapshot.Value.SequenceEqual("replacement"u8.ToArray()))
            {
                return "current"u8.ToArray();
            }

            // Retire the old reference on another connection between reading the row and opening the secret.
            if (logout)
            {
                context.Credentials.Remove(credential);
            }
            else
            {
                credential.Value = "replacement"u8.ToArray();
            }
            context.SaveChanges();
            throw new InvalidOperationException("Retired reference.");
        }

        byte[]? payload = await store.ReadAsync(credential.Category, credential.Key, credential.Type, ReadSecret, default);

        Assert.Equal(logout ? null : "current"u8.ToArray(), payload);
    }

    [Fact]
    public async Task ReadAsync_MissingSecret_PropagatesFailureAfterOneRetry()
    {
        using var database = new AuthenticationDatabaseFixture();
        var store = new CredentialStore(database);
        await using var context = database.CreateDbContext();
        var credential = CreateCredential();
        context.Credentials.Add(credential);
        await context.SaveChangesAsync();

        int attempts = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReadAsync(credential.Category, credential.Key, credential.Type, _ =>
        {
            attempts++;
            throw new InvalidOperationException("Missing secret.");
        }, default));

        Assert.Equal(2, attempts);
        Assert.Equal(credential.Value, (await database.ReadAsync())!.Value);
    }

    private static CredentialEntity CreateCredential() => new()
    {
        Id = Guid.NewGuid().ToString(),
        Category = CredentialCategory.Connector,
        Key = "fixture",
        Type = CredentialValueType.LinkedInAccessToken,
        StorageMethod = CredentialStorageMethod.LinuxKeyring,
        Value = "original"u8.ToArray(),
    };
}
