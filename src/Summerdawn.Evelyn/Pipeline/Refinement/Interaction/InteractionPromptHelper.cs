using System.Globalization;
using System.Text;
using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Provides shared formatting and raw-source helpers for the source-specific interaction prompt builders.
/// </summary>
internal static class InteractionPromptHelper
{
    internal const int MaxEmailMessages = 10;
    internal const int MaxEmailCharactersPerMessage = 255;
    internal const int MaxCalendarBodyCharacters = 1000;
    internal const int CalendarBodyHeadCharacters = 500;
    internal const int CalendarBodyTailCharacters = 500;
    internal const int MaxLinkedInMessages = 8;
    internal const int MaxLinkedInCharactersPerMessage = 300;

    /// <summary>
    /// Extracts display names of people already linked to the interaction.
    /// </summary>
    internal static string[] GetExistingParticipantNames(InteractionEntity interaction) =>
        interaction.Participations
            .Select(participation => participation.ContactIdentity.DisplayName ?? participation.ContactIdentity.Contact?.DisplayName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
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
    internal static string FormatDateRange(DateTime? startedAtUtc, DateTime? endedAtUtc)
    {
        if (startedAtUtc is null)
        {
            return "unknown date";
        }

        if (endedAtUtc is null || endedAtUtc == startedAtUtc)
        {
            return startedAtUtc.Value.ToString("yyyy-MM-dd");
        }

        return $"{startedAtUtc.Value:yyyy-MM-dd} to {endedAtUtc.Value:yyyy-MM-dd}";
    }

    /// <summary>
    /// Appends the saved summary and generated topics in response format. Suggested mentions are new proposals, so existing participants stay in the evidence.
    /// </summary>
    internal static void AppendPreviousEnrichment(StringBuilder builder, InteractionEntity interaction)
    {
        string[] topics = interaction.Attributes
            .Where(attribute => attribute.Type == AttributeType.Topic
                && attribute.SourceKind == DataSourceKind.InteractionEnrichment
                && attribute.SourceMethod == DataSourceMethod.Llm)
            .Select(attribute => attribute.Value)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (!string.IsNullOrWhiteSpace(interaction.Summary) || topics.Length > 0)
        {
            builder.AppendSection("Previous Enrichment");
            builder.Append(JsonSerializer.Serialize(new { interaction.Summary, topics }, JsonSerializerOptions.Web));
        }
    }

    /// <summary>
    /// Samples disjoint slices of the ordered raw rows, which are already unique by message ID.
    /// </summary>
    internal static IReadOnlyList<T> SelectMessagesForPrompt<T>(IReadOnlyList<T> messages, int sampleSize) =>
        messages.Count <= 2 * sampleSize ? messages : [.. messages.Take(sampleSize), .. messages.TakeLast(sampleSize)];

    /// <summary>
    /// Appends timestamped excerpts and counts only usable messages as shown, keeping sample boundaries fixed when text is missing.
    /// </summary>
    internal static void AppendMessageExcerpts(StringBuilder builder, int availableCount, IReadOnlyList<(DateTime? TimestampUtc, string Sender, string? Text)> messages,
        int maxCharacters)
    {
        builder.AppendSection("Message Excerpts");
        builder.AppendLine($"Available messages: {availableCount}");
        builder.AppendLine($"Messages shown: {messages.Count(message => !string.IsNullOrWhiteSpace(message.Text))}");
        if (messages.Count < availableCount)
        {
            // Cleanup and reimports can leave a mix of old and new messages. Label the samples by time only.
            int half = messages.Count / 2;
            builder.AppendLine("Earliest available messages:");
            AppendRange(0, half);
            builder.AppendLine($"Messages omitted between samples: {availableCount - messages.Count}");
            builder.AppendLine("Latest available messages:");
            AppendRange(half, messages.Count);
        }
        else
        {
            AppendRange(0, messages.Count);
        }

        void AppendRange(int start, int end)
        {
            bool hasExcerpts = false;
            for (int i = start; i < end; i++)
            {
                var (timestampUtc, sender, text) = messages[i];
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                string timestamp = timestampUtc?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? "Unknown time";
                string content = text.Trim();
                string excerpt = content[..Math.Min(content.Length, maxCharacters)];
                string name = sender.Length == 0 ? "Unknown sender" : sender;
                builder.AppendLine($"- {timestamp}, {name}: {excerpt.ReplaceLineEndings(Environment.NewLine + "  ")}");
                hasExcerpts = true;
            }

            if (!hasExcerpts)
            {
                builder.AppendLine(availableCount == 0 ? "None." : "Unavailable.");
            }
        }
    }

    /// <summary>
    /// Builds a bounded calendar body snippet that keeps both the opening and closing context.
    /// </summary>
    internal static string BuildCalendarBodyWindow(string? bodyText)
    {
        string normalized = NormalizeWhitespace(bodyText) ?? string.Empty;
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

            if (IdentityHelper.IsOverlappingName(senderName, participantNames))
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
            : IdentityHelper.IsOverlappingName(organizerName, participantNames)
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

            string normalized = IdentityHelper.GetNameKey(clean);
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
            map[IdentityHelper.GetNameKey(name)] = display;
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

        return displayNameMap.TryGetValue(IdentityHelper.GetNameKey(clean), out string? preferred)
            ? preferred
            : ExtractFirstName(clean) is { Length: > 0 } firstName
                ? firstName
                : clean;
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

}
