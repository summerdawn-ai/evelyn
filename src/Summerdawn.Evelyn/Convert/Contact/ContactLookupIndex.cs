using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents the prebuilt indexes used for deterministic contact matching.
/// </summary>
public sealed class ContactLookupIndex
{
    private ContactLookupIndex(IReadOnlyDictionary<string, ContactEntity> contactsById, IReadOnlyDictionary<(
        string Kind, string Value), string> identityIndex,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> nameIndex,
        IReadOnlyDictionary<string, string> fullNameIndex,
        IReadOnlyDictionary<string, string> firstNameIndex)
    {
        ContactsById = contactsById;
        IdentityIndex = identityIndex;
        NameIndex = nameIndex;
        FullNameIndex = fullNameIndex;
        FirstNameIndex = firstNameIndex;
    }

    /// <summary>
    /// Gets the contacts keyed by contact identifier.
    /// </summary>
    public IReadOnlyDictionary<string, ContactEntity> ContactsById { get; }

    /// <summary>
    /// Gets the identity index keyed by normalized identity kind and value.
    /// </summary>
    public IReadOnlyDictionary<(string Kind, string Value), string> IdentityIndex { get; }

    /// <summary>
    /// Gets the normalized-name index keyed by normalized name.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyCollection<string>> NameIndex { get; }

    /// <summary>
    /// Gets the full-name index for names that map to exactly one contact.
    /// </summary>
    public IReadOnlyDictionary<string, string> FullNameIndex { get; }

    /// <summary>
    /// Gets the first-name index for names that map to exactly one contact.
    /// </summary>
    public IReadOnlyDictionary<string, string> FirstNameIndex { get; }

    /// <summary>
    /// Builds a lookup index from the supplied contacts.
    /// </summary>
    /// <param name="contacts">
    /// The contacts to index.
    /// </param>
    /// <returns>
    /// The constructed lookup index.
    /// </returns>
    public static ContactLookupIndex Create(IEnumerable<ContactEntity> contacts)
    {
        var contactsById = contacts.ToDictionary(contact => contact.Id, StringComparer.Ordinal);
        var identityIndex = new Dictionary<(string Kind, string Value), string>();
        var nameIndex = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var fullNameCandidates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var firstNameCandidates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var contact in contactsById.Values)
        {
            foreach (var identity in contact.Identities)
            {
                string? lookupKey = ConvertHeuristics.IdentityLookupKey(identity.Kind, identity.Value);
                if (lookupKey is null)
                {
                    continue;
                }

                identityIndex[(identity.Kind, lookupKey)] = contact.Id;
            }

            foreach (
                string key in ConvertHeuristics.NameKeys(
                    contact.DisplayName, $"{contact.GivenName ?? string.Empty} {contact.FamilyName ?? string.Empty}")
            )
            {
                if (!nameIndex.TryGetValue(key, out var matches))
                {
                    matches = [];
                    nameIndex[key] = matches;
                }

                matches.Add(contact.Id);

                if (!fullNameCandidates.TryGetValue(key, out var fullMatches))
                {
                    fullMatches = [];
                    fullNameCandidates[key] = fullMatches;
                }

                fullMatches.Add(contact.Id);

                string firstToken = key.Split(
                    ' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
                if (firstToken.Length == 0)
                {
                    continue;
                }

                if (!firstNameCandidates.TryGetValue(firstToken, out var firstMatches))
                {
                    firstMatches = [];
                    firstNameCandidates[firstToken] = firstMatches;
                }

                firstMatches.Add(contact.Id);
            }
        }

        var readOnlyNameIndex = nameIndex.ToDictionary(pair => pair.Key, pair => (
            IReadOnlyCollection<string>)pair.Value.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray(),
            StringComparer.OrdinalIgnoreCase);

        var fullNameIndex = fullNameCandidates
            .Where(pair => pair.Value.Count == 1)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Single(), StringComparer.OrdinalIgnoreCase);

        var firstNameIndex = firstNameCandidates
            .Where(pair => pair.Value.Count == 1)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Single(), StringComparer.OrdinalIgnoreCase);

        return new ContactLookupIndex(contactsById, identityIndex, readOnlyNameIndex, fullNameIndex, firstNameIndex);
    }
}
