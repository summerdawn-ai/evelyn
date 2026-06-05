using System.Globalization;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Shared;

using SharedLinkedInProfileEntity = Summerdawn.Evelyn.Database.Shared.Entities.LinkedInProfileEntity;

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
/// <item>Cache miss + inner returns a result → store the result (including 404 tombstones),
/// then return it.</item>
/// </list>
/// </remarks>
public sealed class CachingLinkedInProfileClient(
    EvelynSharedDbContext sharedDbContext, ILinkedInProfileClient? innerClient) : ILinkedInProfileClient
{
    /// <inheritdoc />
    public async Task<LinkedInProfileClientResult?> GetProfileAsync(
        string profileUrl, CancellationToken cancellationToken = default)
    {
        var cached = await sharedDbContext.LinkedInProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.LinkedInProfileUrl == profileUrl, cancellationToken);
        if (cached is not null)
        {
            return new LinkedInProfileClientResult(
                DeserializeProfile(cached.ProfileJson),
                cached.RawResponseJson,
                cached.SourceKind);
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

        string profileJson = JsonSerializer.Serialize(result.Profile);
        var cachedEntity = await sharedDbContext.LinkedInProfiles
            .SingleOrDefaultAsync(profile => profile.LinkedInProfileUrl == profileUrl, cancellationToken);

        if (cachedEntity is null)
        {
            await sharedDbContext.LinkedInProfiles.AddAsync(
                new SharedLinkedInProfileEntity
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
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
