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
    protected static void AddParticipant(ICollection<(string? Address, string? Name, string? LinkedInProfileUrl)> participants, ISet<string> seen, IUserIdentityHelper userIdentityHelper, string? address, string? name, string? linkedInProfileUrl)
    {
        string normalizedAddress = ConversionHeuristics.NormalizeWhitespace(address) ?? string.Empty;
        string normalizedName = ConversionHeuristics.NormalizeWhitespace(name) ?? string.Empty;
        string normalizedUrl = ConversionHeuristics.NormalizeWhitespace(linkedInProfileUrl) ?? string.Empty;
        if (normalizedAddress.Length == 0 && normalizedName.Length == 0 && normalizedUrl.Length == 0)
        {
            return;
        }

        if (userIdentityHelper.IsUserIdentity(normalizedAddress, normalizedName, normalizedUrl) || ConversionHeuristics.LooksAutomated(normalizedAddress, normalizedName))
        {
            return;
        }

        string key = $"{normalizedAddress.ToLowerInvariant()}|{ConversionHeuristics.NormalizeName(normalizedName)}|{normalizedUrl.ToLowerInvariant()}";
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
