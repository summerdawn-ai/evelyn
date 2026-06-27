using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn;

/// <summary>
/// Encodes and parses canonical source references for deterministic derived rows.
/// </summary>
public static class SourceReferenceCodec
{
    /// <summary>
    /// Builds the source reference for one Microsoft contact-backed contact aggregate.
    /// </summary>
    public static string Contact(string contactId) => $"ContactId={NormalizePrimarySegment(contactId)}";

    /// <summary>
    /// Builds the source reference for one Microsoft contact identity row.
    /// </summary>
    public static string MicrosoftContactIdentity(string contactId) => $"ContactId={NormalizePrimarySegment(contactId)}";

    /// <summary>
    /// Builds the source reference for one Microsoft contact email identity row.
    /// </summary>
    public static string MicrosoftEmailIdentity(string contactId, string emailAddress) => $"ContactId={NormalizePrimarySegment(contactId)};EmailAddress={NormalizeEmailSegment(emailAddress)}";

    /// <summary>
    /// Builds the source reference for one Microsoft contact phone identity row.
    /// </summary>
    public static string MicrosoftPhoneIdentity(string contactId, string phoneNumber) => $"ContactId={NormalizePrimarySegment(contactId)};PhoneNumber={NormalizePrimarySegment(phoneNumber)}";

    /// <summary>
    /// Builds the source reference for one LinkedIn connection identity row.
    /// </summary>
    public static string LinkedInConnection(string profileUrl) => $"ProfileUrl={NormalizePrimarySegment(profileUrl)}";

    /// <summary>
    /// Builds the source reference for one calendar event interaction row.
    /// </summary>
    public static string CalendarEvent(string eventId) => $"EventId={NormalizePrimarySegment(eventId)}";

    /// <summary>
    /// Builds the source reference for one email conversation window.
    /// </summary>
    public static string EmailConversation(string conversationId, DateTime? startedAtUtc, DateTime? endedAtUtc) =>
        $"ConversationId={NormalizePrimarySegment(conversationId)};First={CanonicalizeTimestamp(startedAtUtc)};Last={CanonicalizeTimestamp(endedAtUtc)}";

    /// <summary>
    /// Builds the source reference for one LinkedIn conversation window.
    /// </summary>
    public static string LinkedInConversation(string conversationId, DateTime? startedAtUtc, DateTime? endedAtUtc) =>
        $"ConversationId={NormalizePrimarySegment(conversationId)};First={CanonicalizeTimestamp(startedAtUtc)};Last={CanonicalizeTimestamp(endedAtUtc)}";

    /// <summary>
    /// Builds the canonical source reference for one parsed source reference.
    /// </summary>
    public static string Build(ParsedSourceReference sourceReference) =>
        sourceReference.SourceKind switch
        {
            DataSourceKind.MicrosoftContact when sourceReference.Value is not null =>
                $"ContactId={NormalizePrimarySegment(sourceReference.Primary)};EmailAddress={NormalizePrimarySegment(sourceReference.Value)}",
            DataSourceKind.MicrosoftContact =>
                Contact(sourceReference.Primary),
            DataSourceKind.LinkedInConnection =>
                LinkedInConnection(sourceReference.Primary),
            DataSourceKind.CalendarEvent =>
                CalendarEvent(sourceReference.Primary),
            DataSourceKind.EmailConversation =>
                EmailConversation(sourceReference.Primary, DateTime.ParseNullableAsUtc(sourceReference.First), DateTime.ParseNullableAsUtc(sourceReference.Last)),
            DataSourceKind.LinkedInConversation =>
                LinkedInConversation(sourceReference.Primary, DateTime.ParseNullableAsUtc(sourceReference.First), DateTime.ParseNullableAsUtc(sourceReference.Last)),
            _ => throw new ArgumentOutOfRangeException(nameof(sourceReference), sourceReference.SourceKind, "Unsupported source-reference kind."),
        };

    /// <summary>
    /// Parses a canonical source reference into a structured representation.
    /// </summary>
    public static ParsedSourceReference? TryParse(DataSourceKind sourceKind, string sourceReference)
    {
        if (string.IsNullOrWhiteSpace(sourceReference))
        {
            return null;
        }

        return sourceKind switch
        {
            DataSourceKind.MicrosoftContact => TryParseMicrosoftContact(sourceReference),
            DataSourceKind.LinkedInConnection => TryParseLinkedInConnection(sourceReference),
            DataSourceKind.EmailConversation => TryParseConversation(sourceKind, sourceReference),
            DataSourceKind.LinkedInConversation => TryParseConversation(sourceKind, sourceReference),
            DataSourceKind.CalendarEvent => TryParseSingleKey(sourceKind, sourceReference, "EventId"),
            _ => null,
        };
    }

    private static ParsedSourceReference? TryParseMicrosoftContact(string sourceReference)
    {
        var tokenized = TokenizeKeyValuePairs(sourceReference);
        if (tokenized is null || tokenized.Count is not (1 or 2) || !tokenized.TryGetValue("ContactId", out string? contactId) || string.IsNullOrWhiteSpace(contactId))
        {
            return null;
        }

        if (tokenized.Count == 1)
        {
            return new ParsedSourceReference(DataSourceKind.MicrosoftContact, NormalizePrimarySegment(contactId));
        }

        if (!tokenized.TryGetValue("EmailAddress", out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return new ParsedSourceReference(DataSourceKind.MicrosoftContact, NormalizePrimarySegment(contactId), NormalizePrimarySegment(value));
    }

    private static ParsedSourceReference? TryParseLinkedInConnection(string sourceReference)
    {
        var tokenized = TokenizeKeyValuePairs(sourceReference);
        if (tokenized is null || tokenized.Count != 1 || !tokenized.TryGetValue("ProfileUrl", out string? profileUrl) || string.IsNullOrWhiteSpace(profileUrl))
        {
            return null;
        }

        return new ParsedSourceReference(DataSourceKind.LinkedInConnection, NormalizePrimarySegment(profileUrl));
    }

    private static ParsedSourceReference? TryParseConversation(DataSourceKind sourceKind, string sourceReference)
    {
        var tokenized = TokenizeKeyValuePairs(sourceReference);
        if (tokenized is null
            || tokenized.Count != 3
            || !tokenized.TryGetValue("ConversationId", out string? conversationId)
            || !tokenized.TryGetValue("First", out string? first)
            || !tokenized.TryGetValue("Last", out string? last))
        {
            return null;
        }

        return new ParsedSourceReference(sourceKind, NormalizePrimarySegment(conversationId), null, first, last);
    }

    private static ParsedSourceReference? TryParseSingleKey(DataSourceKind sourceKind, string sourceReference, string key)
    {
        var tokenized = TokenizeKeyValuePairs(sourceReference);
        if (tokenized is null || tokenized.Count != 1 || !tokenized.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return new ParsedSourceReference(sourceKind, NormalizePrimarySegment(value));
    }

    private static Dictionary<string, string>? TokenizeKeyValuePairs(string sourceReference)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in sourceReference.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pieces = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pieces.Length != 2 || pieces[0].Length == 0)
            {
                return null;
            }

            values[pieces[0]] = pieces[1];
        }

        return values.Count == 0 ? null : values;
    }

    private static string CanonicalizeTimestamp(DateTime? valueUtc) => 
        valueUtc is null ? string.Empty : valueUtc.Value.ToUniversalTime().ToString("O");
    
    private static string NormalizePrimarySegment(string value) => NormalizeWhitespace(value);

    private static string NormalizeEmailSegment(string value) => NormalizePrimarySegment(value).ToLowerInvariant();
}
