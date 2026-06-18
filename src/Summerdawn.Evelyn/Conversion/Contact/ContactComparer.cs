using System.Text.RegularExpressions;

using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Compares source person references against the persisted contact graph.
/// </summary>
public sealed class ContactComparer
{
    /// <summary>
    /// Attempts to match the supplied source evidence to an existing contact.
    /// </summary>
    /// <param name="dbContext">The derived database context.</param>
    /// <param name="emailAddress">The candidate email address.</param>
    /// <param name="displayName">The candidate display name.</param>
    /// <param name="linkedInProfileUrl">The candidate LinkedIn profile URL.</param>
    /// <param name="sourceKind">The source classification that produced the current evidence.</param>
    /// <param name="sourceMethod">The method that produced the current evidence.</param>
    /// <param name="cancellationToken">Cancels lookup loading.</param>
    /// <returns>The best deterministic match, or <see langword="null"/> when none applies.</returns>
    public async Task<ContactComparisonResult?> MatchAsync(EvelynDerivedDbContext dbContext, string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, CancellationToken cancellationToken = default)
    {
        if (ConversionHeuristics.IsSelf(emailAddress, displayName, linkedInProfileUrl))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(linkedInProfileUrl))
        {
            string? lookupKey = ConversionHeuristics.IdentityLookupKey(ContactIdentityType.LinkedInProfileUrl, linkedInProfileUrl);
            if (lookupKey is not null)
            {
                string? contactId = await FindIdentityMatchAsync(dbContext, ContactIdentityType.LinkedInProfileUrl, lookupKey, cancellationToken);
                if (contactId is not null)
                {
                    return new ContactComparisonResult(contactId, 1.0, $"Matched LinkedIn profile URL {linkedInProfileUrl}.", null);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(emailAddress))
        {
            string? lookupKey = ConversionHeuristics.IdentityLookupKey(ContactIdentityType.EmailAddress, emailAddress);
            if (lookupKey is not null)
            {
                string? contactId = await FindIdentityMatchAsync(dbContext, ContactIdentityType.EmailAddress, lookupKey, cancellationToken);
                if (contactId is not null)
                {
                    return new ContactComparisonResult(contactId, 0.98, $"Matched email address {emailAddress}.", null);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(emailAddress) && ConversionHeuristics.LooksAutomated(emailAddress, displayName))
        {
            return null;
        }

        if (!ConversionHeuristics.LooksLikeFullName(displayName))
        {
            return null;
        }

        string? uniqueContactId = await FindUniqueNameMatchAsync(dbContext, displayName!, cancellationToken);
        if (uniqueContactId is null)
        {
            return null;
        }

        SuggestedContactIdentity? suggestedIdentity = null;
        if (!string.IsNullOrWhiteSpace(emailAddress) && !ConversionHeuristics.LooksAutomated(emailAddress, displayName))
        {
            string? lookupKey = ConversionHeuristics.IdentityLookupKey(ContactIdentityType.EmailAddress, emailAddress);
            if (lookupKey is not null && !await IdentityExistsAsync(dbContext, ContactIdentityType.EmailAddress, lookupKey, cancellationToken))
            {
                suggestedIdentity = new SuggestedContactIdentity(ContactIdentityType.EmailAddress, ConversionHeuristics.NormalizeWhitespace(emailAddress), sourceMethod, sourceKind, false, 0.7,
                    $"Suggested email identity from unique display-name match on '{displayName}'.");
            }
        }

        return new ContactComparisonResult(uniqueContactId, 0.75, $"Matched unique normalized name '{displayName}'.", suggestedIdentity);
    }

    /// <summary>
    /// Finds subject-line contact matches when explicit participant resolution found nobody.
    /// </summary>
    /// <param name="dbContext">The derived database context.</param>
    /// <param name="subject">The calendar-event subject.</param>
    /// <param name="cancellationToken">Cancels lookup loading.</param>
    /// <returns>The subject-derived contact matches.</returns>
    public async Task<IReadOnlyList<ContactResolutionResult>> MatchContactsFromSubjectAsync(EvelynDerivedDbContext dbContext, string? subject, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return [];
        }

        string subjectText = ConversionHeuristics.NormalizeText(subject);
        var contacts = await dbContext.Contacts
            .AsNoTracking()
            .Include(contact => contact.Identities)
            .OrderBy(contact => contact.Id)
            .ToListAsync(cancellationToken);

        var contactRows = contacts
            .Select(contact => new SubjectContactRow(contact, ConversionHeuristics.NameKeys(contact.DisplayName, $"{contact.GivenName ?? string.Empty} {contact.FamilyName ?? string.Empty}")))
            .ToArray();

        var fullNameIndex = contactRows
            .SelectMany(row => row.NameKeys.Where(key => key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2).Select(key => (Key: key, row.Contact)))
            .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(item => item.Contact.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Contact, StringComparer.OrdinalIgnoreCase);

        var firstNameIndex = contactRows
            .SelectMany(row => row.NameKeys.SelectMany(key =>
            {
                string firstToken = key.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                return firstToken.Length == 0 ? [] : new[] { (Key: firstToken, row.Contact) };
            }))
            .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(item => item.Contact.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Contact, StringComparer.OrdinalIgnoreCase);

        var found = new Dictionary<string, ContactResolutionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, contact) in fullNameIndex)
        {
            if ($" {subjectText} ".Contains($" {key} ", StringComparison.OrdinalIgnoreCase) && !ConversionHeuristics.IsSelf(displayName: key))
            {
                found[contact.Id] = new ContactResolutionResult(contact, 0.82, $"Calendar subject contains full name '{key}'.", false);
            }
        }

        var patterns = new List<string>();
        var matchWith = Regex.Match(subjectText, @"\bwith\s+(.+)$", RegexOptions.IgnoreCase);
        if (matchWith.Success)
        {
            patterns.Add(matchWith.Groups[1].Value);
        }

        foreach (string separator in new[] { " + ", " - ", " & " })
        {
            if (subjectText.Contains(separator, StringComparison.Ordinal))
            {
                patterns.AddRange(subjectText.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
        }

        foreach (string pattern in patterns)
        {
            string[] tokens = pattern
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !ConversionHeuristics.NameStopwords.Contains(token))
                .ToArray();

            if (tokens.Length == 0)
            {
                continue;
            }

            string phrase = string.Join(" ", tokens.Take(4));
            if (fullNameIndex.TryGetValue(phrase, out var contact) && !ConversionHeuristics.IsSelf(displayName: phrase))
            {
                found.TryAdd(contact.Id, new ContactResolutionResult(contact, 0.78, $"Calendar subject parsed full-name phrase '{phrase}'.", false));
                continue;
            }

            string firstName = tokens[0];
            if (firstName.Length >= 3 &&
                firstNameIndex.TryGetValue(firstName, out var firstNameContact) &&
                !ConversionHeuristics.IsSelf(displayName: firstName))
            {
                found.TryAdd(firstNameContact.Id, new ContactResolutionResult(firstNameContact, 0.62, $"Calendar subject parsed unique first name '{firstName}'.", false));
            }
        }

        return found.Values.ToArray();
    }

    private static async Task<string?> FindIdentityMatchAsync(EvelynDerivedDbContext dbContext, ContactIdentityType identityType, string lookupKey,
        CancellationToken cancellationToken)
    {
        return await dbContext.ContactIdentities
            .AsNoTracking()
            .Where(identity => identity.Type == identityType && identity.Value.ToLower() == lookupKey)
            .Select(identity => identity.ContactId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static async Task<bool> IdentityExistsAsync(EvelynDerivedDbContext dbContext, ContactIdentityType identityType, string lookupKey, CancellationToken cancellationToken)
    {
        return await dbContext.ContactIdentities
            .AsNoTracking()
            .AnyAsync(identity => identity.Type == identityType && identity.Value.ToLower() == lookupKey, cancellationToken);
    }

    private static async Task<string?> FindUniqueNameMatchAsync(EvelynDerivedDbContext dbContext, string displayName, CancellationToken cancellationToken)
    {
        var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var contacts = await dbContext.Contacts
            .AsNoTracking()
            .Select(contact => new
            {
                contact.Id,
                contact.DisplayName,
                contact.GivenName,
                contact.FamilyName,
            })
            .ToListAsync(cancellationToken);

        foreach (string key in ConversionHeuristics.NameKeys(displayName))
        {
            string[] matches = contacts
                .Where(contact => ConversionHeuristics.NameKeys(contact.DisplayName, $"{contact.GivenName ?? string.Empty} {contact.FamilyName ?? string.Empty}")
                    .Contains(key, StringComparer.OrdinalIgnoreCase))
                .Select(contact => contact.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (matches.Length == 1)
            {
                candidateIds.Add(matches[0]);
            }
            else if (matches.Length > 1)
            {
                return null;
            }
        }

        return candidateIds.Count == 1 ? candidateIds.Single() : null;
    }

    private sealed record SubjectContactRow(ContactEntity Contact, string[] NameKeys);
}
