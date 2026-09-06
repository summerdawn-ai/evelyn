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

Conversations work by having the API create a provider conversation for a first request and return its conversation ID with the response. The client sends that ID with follow-up requests to continue the same conversation. Remembering the ID and any previous messages needed for display is the client's responsibility.

Conversation sessions depend on provider support for persistent conversations; the API does not store session history. Currently, only the `FoundryProject` provider for Microsoft Foundry creates persistent conversations with a stable `conv_*` ID. When configured as a `Responses` provider, Foundry supports follow-up requests differently: each response returns a `resp_*` ID that can be used for the next follow-up, but changes on every response rather than identifying one stable conversation.

Because a conversation ID represents existing conversation state, clients should treat it as sensitive. A future multi-user API must associate conversations with their users before accepting an ID to continue or read a conversation. It may also need persistent storage for each user's conversation list and history.

### Agent Protocols

The API hosts two agents. The internal query agent has the full toolset and is served on `/api/agent` (AG-UI) and `/api/a2a` (A2A). The restricted shared agent is served only on `/api/a2a/share` and is meant for external callers; see [External Sharing](#external-sharing).

The API supports two agent protocols for the same named query agent:

- **AG-UI** is intended for interactive applications. It streams agent updates over Server-Sent Events (SSE).
- **A2A** is intended for agent-to-agent and general remote-agent integration. It supports request/response and streaming task interactions.

Both of these protocols are designed around stable provider conversations. As a result, they only work properly with a provider that supports persistent conversations.

For initial AG-UI or A2A requests, the API intercepts the request, creates a conversation (if the provider supports it), and injects the resulting conversation ID into the request. Later requests reuse that ID and are therefore able to continue the same conversation. AG-UI calls the conversation identifier `threadId`, while A2A calls it `contextId`.

The following sequence illustrates how the hosted protocols create and resume a conversation with a `FoundryProject` provider:

```mermaid
sequenceDiagram
  participant Client
  participant Protocol as AG-UI or A2A ingress
  participant Foundry
  participant Adapter as Stateless session adapter

  Client->>Protocol: First message, no conversation ID
  Protocol->>Foundry: Create conversation
  Foundry-->>Protocol: conv_...
  Protocol->>Adapter: sessionStoreId = conv_...
  Adapter->>Foundry: CreateSessionAsync(conv_...)
  Protocol-->>Client: Response with conv_...

  Client->>Protocol: Next message with conv_...
  Protocol->>Adapter: sessionStoreId = conv_...
  Adapter->>Foundry: CreateSessionAsync(conv_...)
```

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

AG-UI is the streaming interface for UI clients. `POST /api/agent` returns `text/event-stream` events. For a first request, the client sends a run ID and the latest user message without a thread ID:

```json
{
  "runId": "run-1",
  "messages": [
    { "id": "...", "role": "user", "content": "Who have I emailed most in the last month?" }
  ]
}
```

Example response events:

```text
data: {"type":"RUN_STARTED","threadId":"conv_...","runId":"run-1"}

data: {"type":"TEXT_MESSAGE_CONTENT","messageId":"message-2","delta":"You have emailed ..."}

data: {"type":"RUN_FINISHED","threadId":"conv_...","runId":"run-1"}
```

The client should retain the returned `threadId` and send it with the next turn. A supplied `conv_*` ID is passed to Foundry; `resp_*` is accepted only for Responses-provider follow-ups, and other supplied IDs are rejected. AG-UI sends `TEXT_MESSAGE`, `REASONING`, and `TOOL_CALL` events; tool-call arguments are anonymized so that SQL statements, database rows, and raw provider events are not exposed to clients.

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

### External Sharing

`/api/a2a/share` is a separate A2A route group backed by the `share` agent, which only has the restricted `execute_sql_restricted` and `get_share_policy` tools. Keeping it a separate agent on a separate endpoint means an external caller can never reach the internal toolset, even if the model is talked into trying.

Requests to the share endpoint authenticate with a per-share API key in the `X-Api-Key` header, which `ShareApiKeyMiddleware` resolves against `ShareGrant` in `management.db`. Unknown or missing keys are rejected with `401`/`403` before the agent runs, and accepted requests carry the resolved share identity as claims. The globally configured `ApiKey` does not apply to this route group, because share callers present their own key.

The agent itself never sees credentials. `HttpContextShareContext` exposes the authenticated share to the restricted tools, which load the approved profile — friendly name, human-readable policy text, and allowed tables — from `management.db`. Every statement is validated against that profile and run read-only, so the prompt explains the boundary while the tool enforces it.

```http
POST /api/a2a/share/message:send
X-Api-Key: <the key of one share grant>
Content-Type: application/json

{
  "message": {
    "messageId": "message-1",
    "role": "ROLE_USER",
    "parts": [ { "kind": "text", "text": "Who do you know at Contoso?" } ]
  }
}
```

The JSON-RPC binding for the same agent is `/api/a2a/share/rpc`. Create the management database with the dev harness (`create-db-management`) and add a `ShareGrant` row per external caller.

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.

## References

- Agent2Agent (A2A) Protocol Specification: https://a2a-protocol.org/latest/specification/
- Agent-User Interaction (AG-UI) Protocol Documentation: https://docs.ag-ui.com/concepts/architecture
