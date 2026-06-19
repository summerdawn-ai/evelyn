using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Provides shared formatting and raw-source helpers for the source-specific interaction prompt builders.
/// </summary>
internal static class InteractionPromptHelper
{
    internal const int MaxEmailMessages = 10;
    internal const int MaxEmailCharactersPerMessage = 255;
    internal const int MaxCalendarBodyCharacters = 4000;
    internal const int CalendarBodyHeadCharacters = 2000;
    internal const int CalendarBodyTailCharacters = 2000;
    internal const int MaxLinkedInMessages = 8;
    internal const int MaxLinkedInCharactersPerMessage = 300;

    /// <summary>
    /// Extracts the display names of contacts already linked to the interaction.
    /// </summary>
    internal static string[] GetLinkedContactNames(InteractionEntity interaction) =>
        interaction.Participations
            .Select(participation => participation.ContactIdentity.Contact?.DisplayName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Extracts the identifiers of contacts already linked to the interaction.
    /// </summary>
    internal static string[] GetLinkedContactIds(InteractionEntity interaction) =>
        interaction.Participations
            .Select(participation => participation.ContactIdentity.ContactId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Converts stored interaction type codes into lower-case prompt labels.
    /// </summary>
    internal static string FormatInteractionType(InteractionType interactionType) =>
        interactionType switch
        {
            InteractionType.EmailConversation => "email conversation",
            InteractionType.LinkedInConversation => "linkedin conversation",
            InteractionType.CalendarEvent => "calendar event",
            _ => interactionType.ToString(),
        };

    /// <summary>
    /// Builds a short prompt-friendly date range from the stored UTC bounds.
    /// </summary>
    internal static string FormatDateRange(string? startedAtUtc, string? endedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(startedAtUtc))
        {
            return "unknown date";
        }

        if (string.IsNullOrWhiteSpace(endedAtUtc) || endedAtUtc == startedAtUtc)
        {
            return startedAtUtc[..Math.Min(10, startedAtUtc.Length)];
        }

        return $"{startedAtUtc[..Math.Min(10, startedAtUtc.Length)]} to {endedAtUtc[..Math.Min(10, endedAtUtc.Length)]}";
    }

    /// <summary>
    /// Chooses a bounded set of email messages so prompts keep the opening and
    /// closing context without exploding in size.
    /// </summary>
    internal static IReadOnlyList<EmailMessageRecord> SelectEmailMessagesForPrompt(IReadOnlyList<EmailMessageRecord> messages)
    {
        if (messages.Count <= MaxEmailMessages * 2)
        {
            return messages;
        }

        var selected = new List<EmailMessageRecord>(MaxEmailMessages * 2);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var message in messages.Take(MaxEmailMessages).Concat(messages.TakeLast(MaxEmailMessages)))
        {
            if (seen.Add(message.MessageId))
            {
                selected.Add(message);
            }
        }

        return selected;
    }

    /// <summary>
    /// Chooses a bounded set of LinkedIn messages so prompts preserve early and late context.
    /// </summary>
    internal static IReadOnlyList<LinkedInMessageRecord> SelectLinkedInMessagesForPrompt(IReadOnlyList<LinkedInMessageRecord> messages)
    {
        if (messages.Count <= MaxLinkedInMessages * 2)
        {
            return messages;
        }

        var selected = new List<LinkedInMessageRecord>(MaxLinkedInMessages * 2);
        var seen = new HashSet<long>();
        foreach (var message in messages.Take(MaxLinkedInMessages).Concat(messages.TakeLast(MaxLinkedInMessages)))
        {
            if (seen.Add(message.Id))
            {
                selected.Add(message);
            }
        }

        return selected;
    }

    /// <summary>
    /// Builds a bounded calendar body snippet that keeps both the opening and closing context.
    /// </summary>
    internal static string BuildCalendarBodyWindow(string? bodyText)
    {
        string normalized = ConversionHeuristics.NormalizeWhitespace(bodyText);
        if (normalized.Length <= MaxCalendarBodyCharacters)
        {
            return normalized;
        }

        string head = normalized[..CalendarBodyHeadCharacters];
        string tail = normalized[^CalendarBodyTailCharacters..];
        return $"{head} ... {tail}";
    }

    /// <summary>
    /// Infers whether the visible thread is mainly incoming, outgoing, or mixed from sender names.
    /// </summary>
    internal static string? InferDirection<TMessage>(IEnumerable<TMessage> messages, IReadOnlyList<string> participantNames, Func<TMessage, string?> senderSelector)
    {
        bool participantSent = false;
        bool userSent = false;

        foreach (var message in messages)
        {
            string? senderName = senderSelector(message);
            if (string.IsNullOrWhiteSpace(senderName))
            {
                continue;
            }

            if (NamesOverlap(senderName, participantNames))
            {
                participantSent = true;
            }
            else
            {
                userSent = true;
            }
        }

        return participantSent && userSent
            ? "mixed"
            : participantSent
                ? "incoming"
                : userSent
                    ? "outgoing"
                    : null;
    }

    /// <summary>
    /// Infers whether the user was likely the organizer or an invitee based on organizer-name overlap.
    /// </summary>
    internal static string? InferCalendarUserRole(string? organizerName, IReadOnlyList<string> participantNames) =>
        string.IsNullOrWhiteSpace(organizerName)
            ? null
            : NamesOverlap(organizerName, participantNames)
                ? "invitee"
                : "organizer";

    /// <summary>
    /// Builds a stable mapping from normalized names to the shortest unambiguous display form for prompts.
    /// </summary>
    internal static Dictionary<string, string> BuildDisplayNameMap(IEnumerable<string?> names)
    {
        var firstNameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var uniqueNames = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? name in names)
        {
            string clean = string.Join(" ", (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length == 0)
            {
                continue;
            }

            string normalized = NormalizeName(clean);
            if (!seen.Add(normalized))
            {
                continue;
            }

            uniqueNames.Add(clean);
            string firstName = ExtractFirstName(clean);
            if (firstName.Length > 0)
            {
                firstNameCounts[firstName] = firstNameCounts.GetValueOrDefault(firstName, 0) + 1;
            }
        }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in uniqueNames)
        {
            string firstName = ExtractFirstName(name);
            string display = firstName.Length == 0 || firstNameCounts.GetValueOrDefault(firstName, 0) > 1
                ? name
                : firstName;
            map[NormalizeName(name)] = display;
        }

        return map;
    }

    /// <summary>
    /// Picks the prompt display form for a name, usually a first name unless it would be ambiguous.
    /// </summary>
    internal static string PreferredDisplayName(string? name, IReadOnlyDictionary<string, string> displayNameMap)
    {
        string clean = string.Join(" ", (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
        {
            return string.Empty;
        }

        return displayNameMap.TryGetValue(NormalizeName(clean), out string? preferred)
            ? preferred
            : ExtractFirstName(clean) is { Length: > 0 } firstName
                ? firstName
                : clean;
    }

    /// <summary>
    /// Compares names by normalized full, first, and last-name keys to catch abbreviated duplicates.
    /// </summary>
    private static bool NamesOverlap(string? name, IEnumerable<string> candidateNames)
    {
        var nameKeys = BuildNameKeys(name);
        if (nameKeys.Count == 0)
        {
            return false;
        }

        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidateNames)
        {
            candidateKeys.UnionWith(BuildNameKeys(candidate));
        }

        return nameKeys.Overlaps(candidateKeys);
    }

    /// <summary>
    /// Expands a single name into the keys used by prompt-level overlap checks.
    /// </summary>
    private static HashSet<string> BuildNameKeys(string? name)
    {
        string normalized = NormalizeName(name);
        if (normalized.Length == 0)
        {
            return [];
        }

        string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalized };
        if (tokens.Length > 0)
        {
            keys.Add(tokens[0]);
            keys.Add(tokens[^1]);
        }

        return keys;
    }

    /// <summary>
    /// Extracts the leading given-name token, including support for "Last, First" display forms.
    /// </summary>
    private static string ExtractFirstName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string compact = string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (compact.Contains(',', StringComparison.Ordinal))
        {
            string afterComma = compact.Split(',', 2)[1].Trim();
            if (afterComma.Length > 0)
            {
                return afterComma.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            }
        }

        return compact.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    /// <summary>
    /// Normalizes a name for fuzzy prompt comparisons by lowercasing and collapsing punctuation and whitespace.
    /// </summary>
    private static string NormalizeName(string? value) =>
        value is null
            ? string.Empty
            : string.Join(" ", value.Replace(",", " ", StringComparison.Ordinal).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
