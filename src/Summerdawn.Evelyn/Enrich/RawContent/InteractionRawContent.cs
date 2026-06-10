using Summerdawn.Evelyn.Convert;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the raw source material loaded for one interaction-enrichment work item.
/// </summary>
public abstract record InteractionRawContent
{
    /// <summary>
    /// Gets the normalized participant candidates visible in this raw source material.
    /// </summary>
    public abstract IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> ParticipantCandidates { get; }

    /// <summary>
    /// Adds one participant candidate unless it is empty, self, automated, or already seen.
    /// </summary>
    protected static void AddParticipant(
        ICollection<(string? Address, string? Name, string? LinkedInProfileUrl)> participants,
        ISet<string> seen,
        string? address,
        string? name,
        string? linkedInProfileUrl)
    {
        string normalizedAddress = ConvertHeuristics.NormalizeWhitespace(address);
        string normalizedName = ConvertHeuristics.NormalizeWhitespace(name);
        string normalizedUrl = ConvertHeuristics.NormalizeWhitespace(linkedInProfileUrl);
        if (normalizedAddress.Length == 0 && normalizedName.Length == 0 && normalizedUrl.Length == 0)
        {
            return;
        }

        if (ConvertHeuristics.IsSelf(normalizedAddress, normalizedName, normalizedUrl) || ConvertHeuristics.LooksAutomated(normalizedAddress, normalizedName))
        {
            return;
        }

        string normalizedNameKey = ConvertHeuristics.NormalizeName(normalizedName);
        string key = $"{normalizedAddress.ToLowerInvariant()}|{normalizedNameKey}|{normalizedUrl.ToLowerInvariant()}";
        if (!seen.Add(key))
        {
            return;
        }

        participants.Add(
            (
                normalizedAddress.Length == 0 ? null : normalizedAddress,
                normalizedName.Length == 0 ? null : normalizedName, normalizedUrl.Length == 0 ? null : normalizedUrl));
    }
}
