# Summerdawn.Evelyn.Api

Minimal ASP.NET Core host that exposes the Evelyn query agent over HTTP. All business logic lives in `Summerdawn.Evelyn`; this project is a thin composition root and endpoint mapping.

## Overview

The API loads configuration, registers Evelyn services, and exposes query endpoints over HTTP. Requests carry a natural-language question plus an optional `conversationId`; responses carry the agent's answer plus any returned `conversationId` when the selected provider supports conversational state.

### Key Technologies

- **.NET 10** — target framework
- **ASP.NET Core** — web host and endpoint mapping
- **Summerdawn.Evelyn** — all query and service logic

## Architecture

This is an ASP.NET Core minimal API that uses fluent host configuration and endpoint mapping to expose Evelyn's query service over HTTP. The existing JSON endpoint remains synchronous; the streaming endpoint is an additive transport for the same query operation.

### Streaming Queries With HTTP and SSE

`POST /api/query/stream` returns `text/event-stream`. The endpoint disables response caching and intermediary buffering, then uses ASP.NET Core's server-sent event result to serialize each event:

```text
event: query
data: {"type":"Progress","queryId":"...","phase":"ToolStart","label":"Checking the database"}

```

Each event ends with a blank line. JSON property names are camelCase, while enum values are PascalCase because the endpoint uses web JSON defaults plus `JsonStringEnumConverter`.

The request is accepted immediately and the server begins an asynchronous query operation. It sends a `Queued` event, then forwards safe progress events as the agent runs. Database-tool activity is reduced to user-facing labels; answer fragments are accumulated server-side and returned in one final `Answer` event rather than as model tokens. The dashboard requests headers with `ResponseHeadersRead`, reads `data:` lines until each blank-line delimiter, and updates its status while waiting for the final answer.

Only user-safe progress labels leave the API. SQL text, tool arguments and results, private model reasoning, credentials, and raw database rows are not streamed. If the agent fails, the endpoint emits a safe `Error` event; client cancellation closes the stream without a misleading success event. An expired provider conversation is marked with `conversation_expired`, allowing the dashboard to retry with a fresh conversation. The returned `conversationId` is preserved for later turns when the provider supports server-side sessions.

## Usage

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

The API listens on `http://localhost:5000` by default (configurable in `Properties/launchSettings.json`).

### Endpoint

```
POST /api/query
Content-Type: application/json

{ "question": "Who have I emailed most in the last month?", "conversationId": null }
```

Response:

```json
{ "answer": "...", "conversationId": "..." }
```

### Example

```bash
curl -s -X POST http://localhost:5000/api/query \
  -H "Content-Type: application/json" \
  -d '{"question":"Who did I email last week?"}'
```

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.
