using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Shared;

using SharedLinkedInProfileEntity = Summerdawn.Evelyn.Database.Shared.LinkedInProfileEntity;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Wraps an inner <see cref="ILinkedInProfileClient"/> with a persistent shared-database cache so that
/// each profile URL is only fetched from the external API once per cache lifetime.
/// </summary>
/// <remarks>
/// <para>
/// Cache semantics:
/// </para>
/// <list type="bullet">
/// <item>Cache hit → return the stored result immediately (may have a <see langword="null"/>
/// <see cref="LinkedInProfileClientResult.Profile"/> for tombstoned 404s).</item>
/// <item>Cache miss + inner returns <see langword="null"/> → transient failure; return
/// <see langword="null"/> without writing to the cache.</item>
/// <item>Cache miss + inner returns a result with a non-<see langword="null"/> profile → store the result,
/// then return it.</item>
/// <item>Cache miss + inner returns a result whose profile is <see langword="null"/> → return it without writing to the cache.</item>
/// </list>
/// <para>
/// The client serializes all access to its scoped <see cref="EvelynSharedDbContext"/> so callers can
/// treat it as thread-safe even though EF Core contexts themselves are not.
/// </para>
/// </remarks>
public sealed class CachingLinkedInProfileClient(EvelynSharedDbContext sharedDbContext, ILinkedInProfileClient? innerClient) : ILinkedInProfileClient, IDisposable
{
    // This gate makes the cache client safe to share across concurrent callers while it uses one scoped DbContext.
    private readonly SemaphoreSlim cacheGate = new(1, 1);

    /// <inheritdoc />
    public async Task<LinkedInProfileClientResult?> GetProfileAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        await cacheGate.WaitAsync(cancellationToken);
        try
        {
            var cached = await sharedDbContext.LinkedInProfiles
                .AsNoTracking()
                .SingleOrDefaultAsync(profile => profile.LinkedInProfileUrl == profileUrl, cancellationToken);
            if (cached is not null)
            {
                return new LinkedInProfileClientResult(DeserializeProfile(cached.ProfileJson), cached.RawResponseJson, cached.SourceKind);
            }
        }
        finally
        {
            cacheGate.Release();
        }

        if (innerClient is null)
        {
            return null;
        }

        var result = await innerClient.GetProfileAsync(profileUrl, cancellationToken);
        if (result is null)
        {
            return null;
        }

        if (result.Profile is null)
        {
            return result;
        }

        string profileJson = JsonSerializer.Serialize(result.Profile);
        await cacheGate.WaitAsync(cancellationToken);
        try
        {
            var cached = await sharedDbContext.LinkedInProfiles
                .AsNoTracking()
                .SingleOrDefaultAsync(profile => profile.LinkedInProfileUrl == profileUrl, cancellationToken);
            if (cached is not null)
            {
                return new LinkedInProfileClientResult(DeserializeProfile(cached.ProfileJson), cached.RawResponseJson, cached.SourceKind);
            }

            var cachedEntity = await sharedDbContext.LinkedInProfiles
                .SingleOrDefaultAsync(profile => profile.LinkedInProfileUrl == profileUrl, cancellationToken);

            if (cachedEntity is null)
            {
                await sharedDbContext.LinkedInProfiles.AddAsync(
                    new SharedLinkedInProfileEntity
                    {
                        Id = Guid.NewGuid().ToString("D"),
                        LinkedInProfileUrl = profileUrl,
                        SourceKind = result.SourceKind,
                        ProfileJson = profileJson,
                        RawResponseJson = result.RawResponseJson,
                    },
                    cancellationToken);
            }
            else
            {
                cachedEntity.SourceKind = result.SourceKind;
                cachedEntity.ProfileJson = profileJson;
                cachedEntity.RawResponseJson = result.RawResponseJson;
            }

            await sharedDbContext.SaveChangesAsync(cancellationToken);
            return result;
        }
        finally
        {
            cacheGate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => cacheGate.Dispose();

    private static LinkedInProfile? DeserializeProfile(string profileJson)
    {
        try
        {
            return JsonSerializer.Deserialize<LinkedInProfile>(profileJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
