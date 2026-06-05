namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Well-known agent keys as defined in <c>agents.json</c>.
/// </summary>
public static class AgentKeys
{
    /// <summary>
    /// The query agent: answers natural-language questions about the Evelyn database.
    /// </summary>
    public const string Query = "query";

    /// <summary>
    /// The interaction-enrichment agent: summarizes clean interactions and extracts reusable topics.
    /// </summary>
    public const string InteractionEnrichment = "interaction-enrichment";

    /// <summary>
    /// The privacy-filter agent: classifies interactions as private or not.
    /// </summary>
    public const string PrivacyFilter = "privacy-filter";

    /// <summary>
    /// The email-importance-filter agent: classifies conversations as important or not.
    /// </summary>
    public const string EmailImportanceFilter = "email-importance-filter";

    /// <summary>
    /// The event-importance-filter agent: classifies events as important or not.
    /// </summary>
    public const string EventImportanceFilter = "event-importance-filter";

    /// <summary>
    /// The contact-enrichment agent: summarizes contacts and extracts reusable topic tags.
    /// </summary>
    public const string ContactEnrichment = "contact-enrichment";
}
