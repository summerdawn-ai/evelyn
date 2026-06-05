namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Compares source person references against the contact cache using prebuilt indexes.
/// </summary>
public sealed class ContactComparer
{
    /// <summary>
    /// Attempts to match the supplied source evidence to an existing contact.
    /// </summary>
    /// <param name="index">
    /// The contact lookup indexes to search.
    /// </param>
    /// <param name="emailAddress">
    /// The candidate email address.
    /// </param>
    /// <param name="displayName">
    /// The candidate display name.
    /// </param>
    /// <param name="linkedInProfileUrl">
    /// The candidate LinkedIn profile URL.
    /// </param>
    /// <returns>
    /// The best deterministic match, or <see langword="null"/> when none applies.
    /// </returns>
    public ContactComparisonResult? Match(
        ContactLookupIndex index, string? emailAddress, string? displayName, string? linkedInProfileUrl = null)
    {
        if (ConvertHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(linkedInProfileUrl))
        {
            string? lookupKey = ConvertHeuristics.IdentityLookupKey("LinkedInProfileUrl", linkedInProfileUrl);
            if (lookupKey is not null &&
                index.IdentityIndex.TryGetValue(("LinkedInProfileUrl", lookupKey), out string? contactId))
            {
                return new ContactComparisonResult(
                    contactId, 1.0, $"Matched LinkedIn profile URL {linkedInProfileUrl}.", null);
            }
        }

        if (!string.IsNullOrWhiteSpace(emailAddress))
        {
            string? lookupKey = ConvertHeuristics.IdentityLookupKey("EmailAddress", emailAddress);
            if (lookupKey is not null &&
                index.IdentityIndex.TryGetValue(("EmailAddress", lookupKey), out string? contactId))
            {
                return new ContactComparisonResult(contactId, 0.98, $"Matched email address {emailAddress}.", null);
            }
        }

        if (!string.IsNullOrWhiteSpace(emailAddress) && ConvertHeuristics.LooksAutomated(emailAddress, displayName))
        {
            return null;
        }

        foreach (string key in ConvertHeuristics.NameKeys(displayName))
        {
            if (!index.NameIndex.TryGetValue(key, out var candidateIds) || candidateIds.Count != 1)
            {
                continue;
            }

            string contactId = candidateIds.Single();
            SuggestedContactIdentity? suggestedIdentity = null;

            if (!string.IsNullOrWhiteSpace(emailAddress) &&
                !ConvertHeuristics.LooksAutomated(emailAddress, displayName))
            {
                string? lookupKey = ConvertHeuristics.IdentityLookupKey("EmailAddress", emailAddress);
                if (lookupKey is not null && !index.IdentityIndex.ContainsKey(("EmailAddress", lookupKey)))
                {
                    suggestedIdentity = new SuggestedContactIdentity(
                        "EmailAddress",
                        ConvertHeuristics.NormalizeWhitespace(emailAddress),
                        "Derived",
                        false,
                        0.7,
                        $"Derived email identity from unique display-name match on '{displayName}'.");
                }
            }

            return new ContactComparisonResult(
                contactId,
                0.75,
                $"Matched unique normalized name '{displayName}'.",
                suggestedIdentity);
        }

        return null;
    }
}
