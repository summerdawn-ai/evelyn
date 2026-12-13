namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Defines the well-known agent keys from <c>agents.json</c>.
/// </summary>
public static class AgentKeys
{
    /// <summary>
    /// Identifies the assistant agent that answers questions and manages the user's relationship intelligence.
    /// </summary>
    public const string Assistant = "assistant";

    /// <summary>
    /// Identifies the read-only MCP assistant.
    /// </summary>
    internal const string ReadOnlyAssistant = "assistant-read-only";

    /// <summary>
    /// Identifies the federation agent that answers external callers within their approved federation grant policy.
    /// </summary>
    public const string Federation = "federation";

    /// <summary>
    /// Identifies the conversation-enrichment agent that summarizes clean conversations and extracts reusable topics.
    /// </summary>
    public const string ConversationEnrichment = "conversation-enrichment";

    /// <summary>
    /// Identifies the event-enrichment agent that summarizes calendar events, extracts reusable topics, and suggests additional attendees.
    /// </summary>
    public const string EventEnrichment = "event-enrichment";

    /// <summary>
    /// Identifies the privacy-filter agent that classifies interactions as private or not.
    /// </summary>
    public const string PrivacyFilter = "privacy-filter";

    /// <summary>
    /// Identifies the conversation-importance-filter agent that classifies conversations as important or not.
    /// </summary>
    public const string ConversationImportanceFilter = "conversation-importance-filter";

    /// <summary>
    /// Identifies the event-importance-filter agent that classifies events as important or not.
    /// </summary>
    public const string EventImportanceFilter = "event-importance-filter";

    /// <summary>
    /// Identifies the contact-enrichment agent that summarizes contacts and extracts reusable topic tags.
    /// </summary>
    public const string ContactEnrichment = "contact-enrichment";

    /// <summary>
    /// Identifies the contact-deduplication agent that decides whether a contact should attach, promote, or delete.
    /// </summary>
    public const string ContactDeduplication = "contact-deduplication";

    /// <summary>
    /// Identifies the contact-rollup agent that applies interaction-derived patches to one contact.
    /// </summary>
    public const string ContactRollup = "contact-rollup";

    /// <summary>
    /// Identifies the contact-attribution agent that infers one likely first event from LinkedIn timing.
    /// </summary>
    public const string ContactAttribution = "contact-attribution";
}
