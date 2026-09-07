namespace Summerdawn.Evelyn.Sharing;

/// <summary>
/// Represents the approved sharing profile of the caller that a share request is running for.
/// </summary>
/// <param name="ShareId">The identifier of the share grant.</param>
/// <param name="Name">The friendly name of the share.</param>
/// <param name="PolicyText">The approved human-readable policy text.</param>
public sealed record ShareProfile(string ShareId, string Name, string PolicyText);
