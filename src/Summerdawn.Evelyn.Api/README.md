# Summerdawn.Evelyn.Api

Minimal ASP.NET Core host that exposes the Evelyn query agent over HTTP. All business logic lives in `Summerdawn.Evelyn`; this project is a thin composition root and endpoint mapping.

## Overview

The API loads configuration, registers Evelyn services, and exposes the existing JSON query endpoint plus standard AG-UI and A2A protocol adapters over the same named query agent. JSON query requests carry a natural-language question plus an optional `conversationId`; responses carry the agent's answer plus any returned `conversationId` when the selected provider supports conversational state.

### Key Technologies

- **.NET 10** — target framework
- **ASP.NET Core** — web host and endpoint mapping
- **AG-UI** — standard protocol adapter for remote agent clients
- **A2A** — standard agent-to-agent protocol adapter
- **Summerdawn.Evelyn** — all query and service logic

## Architecture

This is an ASP.NET Core minimal API that uses fluent host configuration and endpoint mapping to expose Evelyn's query agent through REST, AG-UI, and A2A. `Program.cs` keeps the route registrations visible at the composition root, while the protocol adapters own transport-specific request, response, and streaming handling.

### Sessions

An agent session represents one conversation's state. The API does not keep the conversation transcript in process when the configured provider supports hosted conversations; instead, the provider stores the history and the API creates a lightweight `AgentSession` that refers to it.

For a Microsoft Foundry Responses provider, a `conv_*` or `resp_*` ID can be supplied to resume a hosted conversation. With a `FoundryProject` provider, the API creates a new Foundry conversation when a hosted-protocol request omits its session ID and returns its `conv_*` ID to the client. Later turns reuse that ID. A plain chat-completions provider, or a Responses provider without a supplied hosted conversation, uses a fresh session for that request.

The client owns the conversation identifier: AG-UI calls it `threadId`, REST calls it `conversationId`, and A2A calls it `contextId`. Different IDs produce separate provider conversations; reusing an ID continues the same conversation. `runId` in AG-UI identifies one invocation, not the conversation.

The API's agent and provider clients are reusable across requests, but sessions are request-selected by these identifiers. Database queries remain against the API's configured Evelyn database; conversation isolation does not create a separate database for each user.

The following sequence illustrates how A2A creates and resumes a Foundry-hosted conversation through the stateless session adapter:

```mermaid
sequenceDiagram
  participant Client
  participant A2A as A2A ingress
  participant Foundry
  participant Adapter as Stateless session adapter

  Client->>A2A: First message, no contextId
  A2A->>Foundry: Create conversation
  Foundry-->>A2A: conv_...
  A2A->>Adapter: sessionStoreId = conv_...
  Adapter->>Foundry: CreateSessionAsync(conv_...)
  A2A-->>Client: Response contextId = conv_...

  Client->>A2A: Next message, contextId = conv_...
  A2A->>Adapter: sessionStoreId = conv_...
  Adapter->>Foundry: CreateSessionAsync(conv_...)
```

### Agent Protocols

The API supports two agent protocols for the same named query agent:

- **AG-UI** is intended for interactive applications such as the Evelyn dashboard. It streams agent updates over Server-Sent Events (SSE), and maps the client's `threadId` to an `AgentSession`.
- **A2A** is intended for agent-to-agent and general remote-agent integration. It supports request/response and streaming task interactions, and maps its `contextId` to an `AgentSession`.

Both protocols use the provider-hosted conversation when the identifier is a Foundry `conv_*` or `resp_*` ID. A supplied identifier with any other prefix is rejected by the hosted-agent session adapter; it is never replaced with a new conversation. The protocol adapter handles transport conversion; the underlying agent and conversation behavior remain the same.

## Usage

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

The API listens on `http://localhost:5000` by default (configurable in `Properties/launchSettings.json`).

### REST

The REST endpoint accepts a natural-language question and an optional provider-managed conversation ID. Use the same `conversationId` for a follow-up question.

```http
POST /api/query
Content-Type: application/json

{ "question": "Who have I emailed most in the last month?", "conversationId": null }
```

Response:

```json
{ "answer": "...", "conversationId": "conv_..." }
```

### AG-UI

AG-UI is the streaming interface for UI clients. `POST /api/agent` returns `text/event-stream` events. The client sends a thread ID, a run ID, and the latest user message:

```json
{
  "threadId": "client-thread-1",
  "runId": "run-1",
  "messages": [
    { "id": "...", "role": "user", "content": "Who have I emailed most in the last month?" }
  ]
}
```

Example response events:

```text
data: {"type":"RUN_STARTED","threadId":"client-thread-1","runId":"run-1"}

data: {"type":"TEXT_MESSAGE_CONTENT","messageId":"message-2","delta":"You have emailed ..."}

data: {"type":"RUN_FINISHED","threadId":"client-thread-1","runId":"run-1"}
```

When `threadId` is omitted, the API creates a provider conversation and returns its `conv_*` ID in the events. A supplied `conv_*` or `resp_*` ID is passed to Foundry; other supplied IDs are rejected. The client should retain the returned `threadId` and send it with the next turn. AG-UI sends `TEXT_MESSAGE`, `REASONING`, and `TOOL_CALL` events; tool-call arguments are anonymized so that SQL statements, database rows, and raw provider events are not exposed to clients.

### A2A

A2A exposes the same question through two transport bindings. Both use the A2A message model and can continue a conversation with `contextId`.

#### HTTP+JSON

HTTP+JSON uses normal HTTP routes and JSON request/response bodies. Send the example question to `/api/a2a/message:send`:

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
  "contextId": "conv_...",
  "parts": [
    { "kind": "text", "text": "You have emailed ..." }
  ]
}
```

When `contextId` is omitted, the response contains a newly created Foundry `conv_*` ID. Reuse it in the next A2A message to continue the same provider-hosted conversation. Supplied `conv_*` and `resp_*` IDs are passed through to Foundry; other supplied IDs are rejected rather than replaced.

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

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.

## References

- Agent2Agent (A2A) Protocol Specification: https://a2a-protocol.org/latest/specification/
- Agent-User Interaction (AG-UI) Protocol Documentation: https://docs.ag-ui.com/concepts/architecture
