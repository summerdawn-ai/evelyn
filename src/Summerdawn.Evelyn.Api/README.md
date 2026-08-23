# Summerdawn.Evelyn.Api

Minimal ASP.NET Core host that exposes the Evelyn query agent over HTTP. All business logic lives in `Summerdawn.Evelyn`; this project is a thin composition root and endpoint mapping.

## Overview

The API loads configuration, registers Evelyn services, and exposes both the existing query endpoints and a standard AG-UI protocol adapter over the same named query agent. Query requests carry a natural-language question plus an optional `conversationId`; responses carry the agent's answer plus any returned `conversationId` when the selected provider supports conversational state.

### Key Technologies

- **.NET 10** — target framework
- **ASP.NET Core** — web host and endpoint mapping
- **HTTP Server-Sent Events** — streaming query progress and answers
- **AG-UI** — standard protocol adapter for remote agent clients
- **Summerdawn.Evelyn** — all query and service logic

## Architecture

This is an ASP.NET Core minimal API that uses fluent host configuration and endpoint mapping to expose Evelyn's query service over HTTP. `Program.cs` keeps the route registrations visible at the composition root, while `QueryEndpointHandlers` owns the request, SSE, and response-handling logic. The existing JSON endpoint remains synchronous; the streaming endpoint is an additive transport for the same query operation.

### Agent Protocol Endpoints

`POST /api/agent` exposes the named query agent through AG-UI SSE. It executes the agent directly and does not route through `QueryService` or replace the existing query endpoints.

When an AG-UI client omits a thread ID, the API creates a Foundry Project conversation and injects its `conv_*` ID as the thread ID. Subsequent requests using that thread ID resume the same provider-managed conversation.

The agent middleware anonymizes `execute_sql` activity to the safe `database_query` name with empty arguments and a fixed completion status. SQL statements, database rows, and provider reasoning never appear in AG-UI output.

### Streaming Queries with HTTP and SSE

`POST /api/query/stream` returns `text/event-stream`. The request flows through the API, query orchestration, and dashboard as follows:

1. The API validates the question, disables caching and intermediary buffering, and starts an SSE response.
2. It immediately sends a `Queued` progress event so the client receives feedback before agent work begins.
3. The query operation emits `Started`, then runs the agent asynchronously.
4. Database tool calls become safe `ToolStart` and `ToolComplete` labels. SQL, arguments, results, and private reasoning remain server-side.
5. When answer text starts, the operation emits `DraftStart` and accumulates the answer on the server. Individual model tokens are not sent to the client.
6. The completed answer is sent as one `Answer` event with the provider conversation ID and token/resource usage when available.
7. The dashboard requests headers with `ResponseHeadersRead`, reads each `data:` line until the blank-line SSE delimiter, and updates its status from progress events.
8. Failures produce a safe `Error` event; cancellation closes the stream without a success event. An expired conversation is marked with `conversation_expired` so the dashboard can retry with a new conversation.

The following shows the separate SSE events from one successful request. Each JSON payload is on one line, and the blank line terminates that event:

```text
event: query
data: {"type":"Progress","queryId":"8f3c...","phase":"Queued","label":"Received your question"}

event: query
data: {"type":"Progress","queryId":"8f3c...","phase":"Started","label":"Thinking about it"}

event: query
data: {"type":"Progress","queryId":"8f3c...","phase":"ToolStart","label":"Checking the database"}

event: query
data: {"type":"Progress","queryId":"8f3c...","phase":"ToolComplete","label":"Got database results"}

event: query
data: {"type":"Progress","queryId":"8f3c...","phase":"DraftStart","label":"Drafting response"}

event: query
data: {"type":"Answer","queryId":"8f3c...","phase":"Completed","answer":"You have 1,205 contacts.","conversationId":"resp_...","usage":{"inputTokenCount":123,"outputTokenCount":45,"totalTokenCount":168}}
```

Each event ends with a blank line. JSON property names are camelCase, while enum values are PascalCase because the endpoint uses web JSON defaults plus `JsonStringEnumConverter`.

## Usage

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

The API listens on `http://localhost:5000` by default (configurable in `Properties/launchSettings.json`).

### Querying

The query endpoint accepts a natural-language question and an optional provider-managed conversation ID.

```
POST /api/query
Content-Type: application/json

{ "question": "Who have I emailed most in the last month?", "conversationId": null }
```

Response:

```json
{ "answer": "...", "conversationId": "..." }
```


#### Streaming Queries

The streaming endpoint uses the same request shape and returns `text/event-stream`:

```
POST /api/query/stream
Content-Type: application/json
Accept: text/event-stream

{ "question": "Who have I emailed most in the last month?", "conversationId": null }
```

For example:

```bash
curl --no-buffer -s -X POST http://localhost:5000/api/query/stream \
  -H "Content-Type: application/json" \
  -H "Accept: text/event-stream" \
  -d '{"question":"Who did I email last week?","conversationId":null}'
```

For streaming responses, see [Streaming Queries with HTTP and SSE](#streaming-queries-with-http-and-sse) in the architecture section.

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.
