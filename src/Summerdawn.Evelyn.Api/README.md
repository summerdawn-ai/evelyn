# Summerdawn.Evelyn.Api

ASP.NET Core host that exposes Evelyn's functionality over web interfaces.

## Overview

The API loads configuration, registers Evelyn services, and exposes four complementary surfaces:

- **REST** provides deterministic, structured resource access for the dashboard and external clients.
- **AG-UI** lets the dashboard and other user interfaces send user messages and receive rich streamed responses.
- **A2A** provides high-level agent-to-agent delegation.
- **MCP** provides access from consumer agent clients that support remote MCP servers.

### Project Structure

```text
Summerdawn.Evelyn.Api/
├── Configuration/ # Configuration sections and extensions
├── Controllers/   # REST resource controllers
├── Models/        # API DTOs and model mapping
├── Protocols/     # AG-UI, A2A, and MCP support
├── Security/      # API-key handlers, policies, and federation context access
└── Program.cs     # Host composition, service registration, and endpoint mapping
```

### Key Technologies

- **.NET 10** — target framework
- **ASP.NET Core** — web host and endpoint mapping
- **Riok.Mapperly** — compile-time API and service-model mapping
- **AG-UI** — standard protocol adapter for remote agent clients
- **A2A** — standard agent-to-agent protocol adapter
- **MCP** — standard tool adapter for consumer agent clients
- **Summerdawn.Evelyn** — all assistant, federation, pipeline, and service logic

## Architecture

`Program.cs` is the composition root for service registration, authentication, CORS, and protocol endpoint mapping. Controllers own ordinary REST resources, while AG-UI, A2A, and MCP use their protocol adapters.

### Agent Protocols

The API supports three agent protocols for the same assistant agent:

- **AG-UI** is intended for the dashboard and other interactive applications. It streams agent updates over Server-Sent Events (SSE).
- **A2A** is intended for agent-to-agent and general remote-agent integration. It supports request/response and streaming task interactions.
- **MCP** is intended for consumer agent clients that can call remote tools but cannot connect to an A2A agent. It exposes one natural-language assistant tool over stateless Streamable HTTP.

A2A and MCP do not expose tool calls or responses, preambles, or thinking traces. If, in the future, we add agent tools whose responses are rendered visually by the dashboard, they should not be added to the assistant agent used for A2A and MCP. Instead, they could be added to MCP as separate MCP Apps tools, using the same UI rendering component as the dashboard.

The adapters for all agent protocols use middleware to log agent execution, handle streaming errors, and anonymize tool calls.

### Authentication

Authentication expects an API key in the `X-Api-Key` header:

- REST controllers, `/check`, AG-UI, normal A2A, and MCP use the configured user API key.
- Federation A2A uses a separate database-backed federation key. A validated key becomes the `FederationGrantId` request claim, which the core federation context accessor exposes to downstream code.

If authentication is set to `None`, the REST, AG-UI, normal A2A, and MCP surfaces allow anonymous access. Missing or invalid credentials receive HTTP 401 Unauthorized.

### Sessions

Evelyn saves each completed turn in a conversation in application storage and restores the message history through Microsoft Agent Framework. For follow-ups, clients should send only the new message and reuse the conversation identifier, even after a server restart. AG-UI uses `threadId`, A2A uses `contextId`, and the MCP tool uses `conversationId`. An unknown identifier starts an empty local history. The agent receives fresh instructions, tools, and current peer or grant information on each turn.

Clients should treat conversation identifiers as sensitive. Owner requests share the local assistant's history. Federation history is scoped to the authenticated grant, even when callers supply the same context ID.

## Usage

It is easiest to run the API through the [Server CLI](../Summerdawn.Evelyn.Server/README.md#usage):

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve api
```

To run the API directly instead:

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

When run directly, the API listens on `http://localhost:5001` by default (configurable in `Properties/launchSettings.json`).

### REST

REST is the interface for non-agent interactions, such as managing settings and application configuration.

#### Federation

Authenticated API administrators manage grants at `/api/federation/grants` and peers at `/api/federation/peers`. Grant list responses omit API keys; grant creation and `GET /api/federation/grants/{id}` include the plaintext WIP key so it can be delivered to the caller. Peer list responses omit API keys; `GET /api/federation/peers/{id}`, creation, and update include the editable plaintext peer API key for administration. Peer create and update requests include a peer endpoint and key, validate `GET {endpoint}/policy` first, and persist the returned caller policy. Names are unique case-insensitively within grants and within peers; conflicts return HTTP 409.

### AG-UI

AG-UI is the streaming interface for UI clients. `POST /api/agent` returns `text/event-stream` events. For a first request, the client generates a thread ID and sends it with a run ID and the latest user message:

```json
{
  "threadId": "thread-1",
  "runId": "run-1",
  "messages": [
    { "id": "...", "role": "user", "content": "Who have I emailed most in the last month?" }
  ]
}
```

Example response events:

```text
data: {"type":"RUN_STARTED","threadId":"thread-1","runId":"run-1"}

data: {"type":"TEXT_MESSAGE_CONTENT","messageId":"message-2","delta":"You have emailed ..."}

data: {"type":"RUN_FINISHED","threadId":"thread-1","runId":"run-1"}
```

The client should retain the returned `threadId` and send it with a new `runId` for each follow-up. AG-UI sends `TEXT_MESSAGE`, `REASONING`, and `TOOL_CALL` events; tool-call arguments are anonymized so that SQL statements, database rows, and raw provider events are not exposed to clients.

### A2A

A2A exposes the assistant agent through two transport bindings. Both use the A2A message model and can continue a conversation with `contextId`.

#### HTTP+JSON

HTTP+JSON uses normal HTTP routes and JSON request/response bodies. Questions are sent to `/api/a2a/message:send`:

```http
POST /api/a2a/message:send
Content-Type: application/json

{
  "message": {
    "messageId": "message-1",
    "role": "ROLE_USER",
    "parts": [
      { "kind": "text", "text": "Who have I emailed most in the last month?" }
    ]
  }
}
```

Example response:

```json
{
  "messageId": "message-2",
  "role": "agent",
  "contextId": "thread-1",
  "parts": [
    { "kind": "text", "text": "You have emailed ..." }
  ]
}
```

The client should reuse the returned `contextId` in subsequent A2A messages to continue a conversation, or omit `contextId` to start a new one.

#### JSON-RPC

JSON-RPC uses one endpoint, `/api/a2a/rpc`, and wraps the same A2A message in a JSON-RPC envelope. It is useful for clients that already use JSON-RPC's method, parameter, request ID, and error conventions:

```http
POST /api/a2a/rpc
Content-Type: application/json

{
  "jsonrpc": "2.0",
  "id": "request-1",
  "method": "SendMessage",
  "params": {
    "message": {
      "messageId": "message-1",
      "role": "ROLE_USER",
      "parts": [
        { "kind": "text", "text": "Who have I emailed most in the last month?" }
      ]
    }
  }
}
```

The JSON-RPC response places the A2A result in its `result` member and returns the JSON-RPC request `id`. HTTP+JSON and JSON-RPC reach the same agent; the difference is the wire envelope and endpoint, not the agent or session model. `GET /api/a2a/card` returns the A2A agent card.

### A2A Federation

Federated callers use the same A2A request and response formats described above through `/api/a2a/federation`. They authenticate with an API key in the `X-Api-Key` header. Access is granted only when the key matches an approved federation grant, while missing or invalid federation keys return HTTP 401 Unauthorized. The caller's data access is limited by the grant's policy, and rate-limited with a per-grant quota.

```http
POST /api/a2a/federation/message:send
X-Api-Key: <the key of one federation grant>
```

The JSON-RPC binding is `/api/a2a/federation/rpc`.

#### Validation

`GET /api/a2a/federation/policy` uses the same federation-key middleware and returns the authenticated grant's name and current policy. It is used by peer administration to validate supplied peer credentials before a peer is saved.

### MCP

MCP exposes `/api/mcp` as a stateless Streamable HTTP server. Consumer agent clients can use its `ask_agent` tool to send a natural-language question to Evelyn:

```http
POST /api/mcp
Accept: application/json, text/event-stream
Content-Type: application/json
MCP-Protocol-Version: 2025-06-18

{
  "jsonrpc": "2.0",
  "id": 1,
  "method": "tools/call",
  "params": {
    "name": "ask_agent",
    "arguments": {
      "question": "How many contacts are in my database?"
    }
  }
}
```

Example response:

```json
{
  "jsonrpc": "2.0",
  "id": 1,
  "result": {
    "content": [
      {
        "type": "text",
        "text": "{\"answer\":\"You have 4 contacts in your database.\",\"conversationId\":\"thread-1\"}"
      }
    ],
    "isError": false
  }
}
```

For a follow-up question, the client supplies the returned conversation ID as the tool's optional `conversationId` argument. The MCP client is responsible for retaining that ID.

## Configuration

The API loads settings through the normal ASP.NET Core configuration providers. Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, and environment variables can override them.

General Evelyn settings live under the `Evelyn` key and are documented in the corresponding section of the [Core project README](../Summerdawn.Evelyn/README.md#configuration). API-specific settings are documented below.

### Configuration Reference

#### Authentication

The public `AuthenticationSection` in this project's `Configuration` namespace represents the root `Authentication` section read during API composition.

|Name|Type|Description|Example|
|----|----|-----------|-------|
|Mode|`AuthenticationMode`|Normal API authentication mode. Use `None` for anonymous access or `ApiKey` to require the configured API key|`"ApiKey"`|
|ApiKey|`string` (required when `Mode` is `ApiKey`)|API key expected in the `X-Api-Key` header. Ignored when `Mode` is `None`|`"api-key-value"`|

## Resources

- [Agent2Agent (A2A) Protocol Specification](https://a2a-protocol.org/latest/specification/)
- [Agent-User Interaction (AG-UI) Protocol Documentation](https://docs.ag-ui.com/concepts/architecture)
- [Model Context Protocol Documentation](https://modelcontextprotocol.io/)
