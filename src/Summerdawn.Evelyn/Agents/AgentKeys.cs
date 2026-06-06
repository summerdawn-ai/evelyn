namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Defines the well-known agent keys from <c>agents.json</c>.
/// </summary>
public static class AgentKeys
{
    /// <summary>
    /// Identifies the query agent that answers natural-language questions about the Evelyn database.
    /// </summary>
    public const string Query = "query";

    /// <summary>
    /// Identifies the interaction-enrichment agent that summarizes clean interactions and extracts reusable topics.
    /// </summary>
    public const string InteractionEnrichment = "interaction-enrichment";

    /// <summary>
    /// Identifies the privacy-filter agent that classifies interactions as private or not.
    /// </summary>
    public const string PrivacyFilter = "privacy-filter";

    /// <summary>
    /// Identifies the email-importance-filter agent that classifies conversations as important or not.
    /// </summary>
    public const string EmailImportanceFilter = "email-importance-filter";

    /// <summary>
    /// Identifies the event-importance-filter agent that classifies events as important or not.
    /// </summary>
    public const string EventImportanceFilter = "event-importance-filter";

    /// <summary>
    /// Identifies the contact-enrichment agent that summarizes contacts and extracts reusable topic tags.
    /// </summary>
    public const string ContactEnrichment = "contact-enrichment";
}
