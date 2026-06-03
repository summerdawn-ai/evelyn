using System.Globalization;
using System.Text.Json;

using Summerdawn.Evelyn.Database.Shared;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Wraps an inner <see cref="ILinkedInProfileClient"/> with a persistent shared-database cache so that
/// each profile URL is only fetched from the external API once per cache lifetime.
/// <para>
/// Cache semantics:
/// <list type="bullet">
/// <item>Cache hit → return the stored result immediately (may have a <see langword="null"/>
/// <see cref="LinkedInProfileClientResult.Profile"/> for tombstoned 404s).</item>
/// <item>Cache miss + inner returns <see langword="null"/> → transient failure; return
/// <see langword="null"/> without writing to the cache.</item>
/// <item>Cache miss + inner returns a result → store the result (including 404 tombstones),
/// then return it.</item>
/// </list>
/// </para>
/// </summary>
public sealed class CachingLinkedInProfileClient(
    IEvelynSharedRepository sharedRepository,
    ILinkedInProfileClient? innerClient) : ILinkedInProfileClient
{
    /// <inheritdoc />
    public async Task<LinkedInProfileClientResult?> GetProfileAsync(
        string profileUrl,
        CancellationToken cancellationToken = default)
    {
        var cached = await sharedRepository.LoadLinkedInProfileAsync(profileUrl, cancellationToken);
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

        await sharedRepository.UpsertLinkedInProfileAsync(
            new LinkedInProfileRecord(
                Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                profileUrl,
                result.SourceKind,
                JsonSerializer.Serialize(result.Profile),
                result.RawResponseJson),
            cancellationToken);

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
