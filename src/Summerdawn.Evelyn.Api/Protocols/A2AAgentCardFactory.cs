using A2A;

namespace Summerdawn.Evelyn.Api.Protocols;

/// <summary>
/// Creates the agent cards published by Evelyn's A2A endpoints.
/// </summary>
internal static class A2AAgentCardFactory
{
    /// <summary>
    /// Creates an agent card with the interfaces, capabilities, skill, and API-key security metadata advertised by an Evelyn A2A surface.
    /// </summary>
    public static AgentCard Create(string name, string description, string httpPath, string rpcPath, string securitySchemeName,
        bool requiresAuthentication)
    {
        List<SecurityRequirement> securityRequirements = requiresAuthentication
            ? [
                new SecurityRequirement
                {
                    Schemes = new Dictionary<string, StringList>
                    {
                        [securitySchemeName] = new StringList { List = [] }
                    }
                }
            ]
            : [];

        return new AgentCard
        {
            Name = name,
            Description = description,
            Version = "1.0.0",
            DocumentationUrl = "https://github.com/summerdawn-ai/evelyn",
            Provider = new AgentProvider
            {
                Organization = "Summerdawn.ai",
                Url = "https://summerdawn.ai"
            },
            SupportedInterfaces =
            [
                new AgentInterface
                {
                    Url = httpPath,
                    ProtocolBinding = "HTTP+JSON",
                    ProtocolVersion = "1.0"
                },
                new AgentInterface
                {
                    Url = rpcPath,
                    ProtocolBinding = "JSONRPC",
                    ProtocolVersion = "1.0"
                }
            ],
            Capabilities = new AgentCapabilities
            {
                Streaming = true,
                PushNotifications = false,
                ExtendedAgentCard = false
            },
            Skills =
            [
                new AgentSkill
                {
                    Id = "evelyn-assistant",
                    Name = "Evelyn assistant",
                    Description = "Answers questions using Evelyn's configured agent and data tools.",
                    Tags = ["assistant", "question-answering"],
                    Examples = ["Who have I emailed most in the last month?"],
                    InputModes = ["text/plain"],
                    OutputModes = ["text/plain"],
                    SecurityRequirements = securityRequirements
                }
            ],
            DefaultInputModes = ["text/plain"],
            DefaultOutputModes = ["text/plain"],
            SecuritySchemes = new Dictionary<string, SecurityScheme>
            {
                [securitySchemeName] = new SecurityScheme
                {
                    ApiKeySecurityScheme = new ApiKeySecurityScheme
                    {
                        Name = "X-Api-Key",
                        Description = "API key supplied in the X-Api-Key request header.",
                        Location = "header"
                    }
                }
            },
            SecurityRequirements = securityRequirements
        };
    }
}
