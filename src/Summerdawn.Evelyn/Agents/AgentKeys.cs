namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Well-known agent keys as defined in <c>agents.json</c>.
/// </summary>
public static class AgentKeys
{
    /// <summary>The query agent: answers natural-language questions about the Evelyn database.</summary>
    public const string Query = "query";

    /// <summary>The interaction-enrichment agent: summarizes clean interactions and extracts reusable topics.</summary>
    public const string InteractionEnrichment = "interaction-enrichment";
}
