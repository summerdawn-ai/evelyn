# Agents

This document describes Evelyn's LLM agents and their model-facing capabilities. An agent is the reasoning component; callers and tool handlers own data loading, persistence, and transport.

For the coding agent instructions on how to work in this repository, see [AGENTS.md](../AGENTS.md). For the use of agents in Evelyn's ingest and refinement pipeline, see [PIPELINE.md](PIPELINE.md).

## Overview

Agent definitions are declared in [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json) and loaded by [`AIAgentFactory`](../src/Summerdawn.Evelyn/Agents/AIAgentFactory.cs). Each definition selects an embedded instruction resource, an agent type, runtime messages, and model-facing tools.

Static instructions define the agent's role, decision rules and response format. Runtime messages supply current information from Evelyn, such as the available sharing peers or the caller's approved federation grant. A refinement prompt supplies the evidence for one pipeline decision as a user message. See [Input Data](../src/Summerdawn.Evelyn/Agents/Instructions/README.md#input-data) for how to present and reference these inputs.

### Agent Types

Evelyn has three agent types.

- **Pipeline** agents are stateless, single-turn workers. Each processes one unit of data and returns a structured JSON result.
- **Assistant** answers the owner's questions and maintains the owner's conversation history.
- **Federation** answers external callers and keeps conversation history separate for each grant.

Model selection is configured separately through `Evelyn:Agents:Types`. See the [core project configuration](../src/Summerdawn.Evelyn/README.md#configuration).

### Agent Tools

Evelyn agents have three types of tools at their disposal:

- **Built-in tools** provide core functionality across all three agent types and are defined by Evelyn.
- **Provider tools** are optional and are executed by a model provider rather than by Evelyn.
- **MCP tools** are optional, configured by the user, and provided and described by their MCP servers (or by gateways such as [Mcpifier](https://github.com/summerdawn-ai/mcpifier/)).

A provider tool is available only when its name is configured on the agent type's provider, listed in the agent type's `AllowedTools`, and the named agent has `AllowProviderTools` enabled in `agents.json`. Likewise, an MCP tool is available only when its name is configured on a server, listed in the agent type's `AllowedTools`, and the named agent has `AllowMcpTools` enabled in `agents.json`.

## Conversational Agents

The assistant and federation agents are defined in [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json), with instructions embedded as Markdown files from [`Agents/Instructions`](../src/Summerdawn.Evelyn/Agents/Instructions).

To continue a conversation, Evelyn automatically loads user messages, assistant responses, tool calls and results from [conversation history](DATAMODEL.md#conversation-history-and-context).

### Assistant

**Key:** `assistant`  
**Type:** `Assistant`\
**Instructions:** [`assistant-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/assistant-instructions.md)  
**Built-in tools:** `query_database`, `ask_another_agent`, `list_federation_peers`, `list_federation_grants`, `create_federation_grant`, `update_federation_grant`, `delete_federation_grant`  
**Provider tools:** Yes  
**MCP tools:** Yes  
**Detailed tool errors:** No

Answers natural-language questions about the owner's relationship history and contact network. It can use the owner's database, ask configured external peers within their approved policies, and manage inbound sharing grants. Peer names and policies are supplied through a fresh runtime message.

The assistant returns self-contained natural-language answers. Dashboard tool activity is optional presentation; clients must not need it to understand the final response.

If MCP tools are configured, the assistant may use them to retrieve up-to-date public information about a contact or event.

### Federation

**Key:** `federation`  
**Type:** `Federation`\
**Instructions:** [`federation-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/federation-instructions.md)  
**Built-in tools:** `query_database_federation`  
**Provider tools:** No  
**MCP tools:** No  
**Detailed tool errors:** No

Answers external callers through the separate `/api/a2a/federation` endpoint. It is deliberately a second agent rather than a mode of the assistant, so external callers cannot reach the internal toolset. The authenticated caller's approved grant is supplied in a fresh runtime message.

The federation query capability currently shares the same read-only executor as the other database query variants. Deterministic policy validation is not part of this tool-separation change; policy enforcement remains agent-based and the existing security decision for future validation still applies.

Federation agents do not have access to MCP tools for security and cost reasons.

## Pipeline Agents

Like conversational agents, pipeline agents are defined in [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json), with instructions embedded as Markdown files from [`Agents/Instructions`](../src/Summerdawn.Evelyn/Agents/Instructions).

### Privacy Filter

**Key:** `privacy-filter`  
**Type:** `Pipeline`  
**Instructions:** [`privacy-filter-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/privacy-filter-instructions.md)  
**Built-in tools:** None  
**Provider tools:** No  
**MCP tools:** No  

Determines whether an interaction contains clearly sensitive personal, medical, legal, financial, or family-conflict content that should be hidden from relationship intelligence. When uncertain, it defaults to not private.

### Conversation Importance Filter

**Key:** `conversation-importance-filter`  
**Type:** `Pipeline`  
**Instructions:** [`conversation-importance-filter-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/conversation-importance-filter-instructions.md)  
**Built-in tools:** None  
**Provider tools:** No  
**MCP tools:** No

Filters automated noise such as newsletters, marketing messages, system alerts, and confirmations while keeping real human communication. LinkedIn conversations currently reuse this agent.

### Event Importance Filter

**Key:** `event-importance-filter`  
**Type:** `Pipeline`  
**Instructions:** [`event-importance-filter-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/event-importance-filter-instructions.md)  
**Built-in tools:** None  
**Provider tools:** No  
**MCP tools:** No

Filters personal tasks, reminders, and solo blockers while keeping social and professional occasions, including named events that may identify when the user met someone.

### Conversation Enrichment

**Key:** `conversation-enrichment`  
**Type:** `Pipeline`  
**Instructions:** [`conversation-enrichment-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/conversation-enrichment-instructions.md)  
**Built-in tools:** None  
**Provider tools:** No  
**MCP tools:** No

Revises the saved summary and topics of an email or LinkedIn conversation using the available message excerpts, even when earlier messages are missing.

### Event Enrichment

**Key:** `event-enrichment`  
**Type:** `Pipeline`  
**Instructions:** [`event-enrichment-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/event-enrichment-instructions.md)  
**Built-in tools:** None  
**Provider tools:** Yes  
**MCP tools:** Yes  
**Detailed tool errors:** No

Revises the saved event summary and topics using the latest calendar entry and suggests additional people mentioned in the event.

If MCP tools are configured, the agent may use them to retrieve additional information about a public event.

### Contact Enrichment

**Key:** `contact-enrichment`  
**Type:** `Pipeline`  
**Instructions:** [`contact-enrichment-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/contact-enrichment-instructions.md)  
**Built-in tools:** None  
**Provider tools:** Yes  
**MCP tools:** Yes  
**Detailed tool errors:** No

Revises canonical contact details, the objective summary, attributes and public-profile notes while preserving facts that missing sources cannot confirm again.

If MCP tools are configured, the agent may use them to retrieve public profile information about a contact.

### Contact Deduplication

**Key:** `contact-deduplication`  
**Type:** `Pipeline`  
**Instructions:** [`contact-deduplication-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/contact-deduplication-instructions.md)  
**Built-in tools:** `query_database_deduplication`  
**Provider tools:** No  
**MCP tools:** No  
**Detailed tool errors:** Yes

Decides whether one unresolved identity should attach to an existing contact, promote into a new contact, remain unresolved, or be deleted. Its query description states that source `Participation` has no `ContactId`; contact ids are read from `ContactIdentity`.

### Contact Attribution

**Key:** `contact-attribution`  
**Type:** `Pipeline`  
**Instructions:** [`contact-attribution-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/contact-attribution-instructions.md)  
**Built-in tools:** `query_database_attribution`  
**Provider tools:** No  
**MCP tools:** No  
**Detailed tool errors:** Yes

Infers one likely first calendar-event interaction for an eligible LinkedIn contact. Deterministic guardrails select the contact and candidate window; the agent makes only the fuzzy choice among the complete current candidate set or abstains.

### Contact Rollup

**Key:** `contact-rollup`  
**Type:** `Pipeline`  
**Instructions:** [`contact-rollup-instructions.md`](../src/Summerdawn.Evelyn/Agents/Instructions/contact-rollup-instructions.md)  
**Built-in tools:** None  
**Provider tools:** No  
**MCP tools:** No

Reviews the saved relationship against recent or full interaction history. Returns the complete history, relationship category, strength and rollup-owned attributes.

## Built-In Tools

Tool descriptions for built-in tools are embedded Markdown resources stored beside the tool handlers under [`Agents/Tools/Descriptions`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions). They own tool-specific schemas, conventions, examples, and output guidance, while agent instructions contain role, behavior, and cross-capability policy. Tool results remain structured data, and the dashboard owns localized tool-activity rendering.

If a tool call fails, the calling agent receives an error response and is allowed to try again a limited number of times. Whether the error response is generic or includes details about the failure is configurable per agent.

For query tools, anonymization middleware strips raw SQL arguments and JSON result payloads before the tool calls are streamed to the client. This is a presentation convenience, not a security boundary.

### Query

#### Query Database

**Name:** `query_database`  
**Description:** [`query-database-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/query-database-description.md)  
**Handler:** [`QueryDatabaseToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/QueryDatabaseToolHandler.cs)

Provides the assistant with broad relationship-intelligence queries against the SQLite graph database. It accepts exactly one read-only `SELECT` statement or CTE and returns a JSON array of row objects.

#### Query Database Deduplication

**Name:** `query_database_deduplication`
**Description:** [`query-database-deduplication-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/query-database-deduplication-description.md)
**Handler:** [`QueryDatabaseToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/QueryDatabaseToolHandler.cs)

Provides the contact-deduplication agent with the base-table schema and explicit guidance that source `Participation` has no `ContactId` column. It uses the shared read-only SQL executor.

#### Query Database Attribution

**Name:** `query_database_attribution`
**Description:** [`query-database-attribution-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/query-database-attribution-description.md)
**Handler:** [`QueryDatabaseToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/QueryDatabaseToolHandler.cs)

Provides contact attribution with a separate description based on the visible `InteractionForQuery` and resolved `ParticipationForQuery` views.

#### Query Database Federation

**Name:** `query_database_federation`  
**Description:** [`query-database-federation-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/query-database-federation-description.md)  
**Handler:** [`QueryDatabaseToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/QueryDatabaseToolHandler.cs)

Provides the federation agent with a policy-oriented description of the same read-only graph-data query surface. The agent receives the caller's approved policy separately.

### Federation

#### Ask Another Agent

**Name:** `ask_another_agent`  
**Description:** [`ask-another-agent-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/ask-another-agent-description.md)  
**Handler:** [`AskAnotherAgentToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/AskAnotherAgentToolHandler.cs)

Forwards one natural-language question to a configured peer over A2A. Endpoint URLs and credentials stay inside the handler.

#### List Federation Peers

**Name:** `list_federation_peers`  
**Description:** [`list-federation-peers-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/list-federation-peers-description.md)  
**Handler:** [`FederationToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/FederationToolHandler.cs)

Lists configured sharing peers with model-safe names and policies. Peer administration remains in the Sharing dashboard.

#### List Federation Grants

**Name:** `list_federation_grants`  
**Description:** [`list-federation-grants-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/list-federation-grants-description.md)  
**Handler:** [`FederationToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/FederationToolHandler.cs)

Lists inbound sharing grants without API keys.

#### Create Federation Grant

**Name:** `create_federation_grant`  
**Description:** [`create-federation-grant-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/create-federation-grant-description.md)  
**Handler:** [`FederationToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/FederationToolHandler.cs)

Creates an inbound sharing grant without exposing its generated API key to the model.

#### Update Federation Grant

**Name:** `update_federation_grant`  
**Description:** [`update-federation-grant-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/update-federation-grant-description.md)  
**Handler:** [`FederationToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/FederationToolHandler.cs)

Updates an inbound sharing grant's name and policy without rotating its API key.

#### Delete Federation Grant

**Name:** `delete_federation_grant`  
**Description:** [`delete-federation-grant-description.md`](../src/Summerdawn.Evelyn/Agents/Tools/Descriptions/delete-federation-grant-description.md)  
**Handler:** [`FederationToolHandler`](../src/Summerdawn.Evelyn/Agents/Tools/FederationToolHandler.cs)

Deletes an inbound sharing grant without exposing its identifier or API key in the response.

## Provider Tools

Provider tools are hosted and executed by the model provider and limited to supporting `Responses` and `FoundryProject` providers. 

The only currently supported provider tool is `web_search`.
When an agent chooses to search, the provider executes the search and returns results for the agent to use in its answer or enrichment.

Due to the privacy implications of performing a web search with user data, provider tools sre disabled by default. They are are configured through `Evelyn:Agents:Providers:Tools` and made available to agents through `Evelyn:Agents:Types`. See the corresponding section in the [Server README](../src/Summerdawn.Evelyn.Server/README.md#configuring-provider-tools).

## MCP Tools

MCP tools are described by their MCP servers and composed with the built-in tools at agent creation. Guidance for these tools is provided solely by their descriptions - Evelyn's agent instructions or prompts do not reference or explain any MCP tools. Evelyn does not cache tool lookup results, so tool descriptions should guide when existing information should be reused or refreshed.

On first use of a configured MCP server, [`McpToolRegistry`](../src/Summerdawn.Evelyn/Agents/Tools/McpToolRegistry.cs) launches or connects to the server through the MCP SDK and asks the server for its tools, and [`AIAgentFactory`](../src/Summerdawn.Evelyn/Agents/AIAgentFactory.cs) adds the selected tools, including their server-provided descriptions and schemas, directly to the eligible agent through Agent Framework. Later agent constructions reuse the cached connection and definitions; restart Evelyn to pick up changed tool metadata.

If an agent decides to call an MCP tool, the MCP client sends that call to the external server and returns its result to the agent as evidence. If the tool call fails, the agent is informed by the framework, just as with built-in tools, and may decide to try again. A crashed stdio MCP server is surfaced to tool calls and is not automatically restarted.

MCP tools are configured through `Evelyn:Agents:McpServers` and made available to agents through `Evelyn:Agents:Types`. See the corresponding section in the [Server README](../src/Summerdawn.Evelyn.Server/README.md#configuring-mcp-tools).
