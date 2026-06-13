using Summerdawn.Evelyn.Conversion;

namespace Summerdawn.Evelyn.Refinement;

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
    protected static void AddParticipant(ICollection<(string? Address, string? Name, string? LinkedInProfileUrl)> participants, ISet<string> seen, string? address, string? name, string? linkedInProfileUrl)
    {
        string normalizedAddress = ConversionHeuristics.NormalizeWhitespace(address);
        string normalizedName = ConversionHeuristics.NormalizeWhitespace(name);
        string normalizedUrl = ConversionHeuristics.NormalizeWhitespace(linkedInProfileUrl);
        if (normalizedAddress.Length == 0 && normalizedName.Length == 0 && normalizedUrl.Length == 0)
        {
            return;
        }

        if (ConversionHeuristics.IsSelf(normalizedAddress, normalizedName, normalizedUrl) || ConversionHeuristics.LooksAutomated(normalizedAddress, normalizedName))
        {
            return;
        }

        string normalizedNameKey = ConversionHeuristics.NormalizeName(normalizedName);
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
