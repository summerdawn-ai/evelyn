# Summerdawn.Evelyn.Api

Minimal ASP.NET Core host that exposes the Evelyn query agent over HTTP. All business logic lives in `Summerdawn.Evelyn`; this project is a thin composition root and endpoint mapping.

## Overview

The API loads configuration, registers Evelyn services, and exposes the existing JSON query endpoint plus a standard AG-UI protocol adapter over the same named query agent. JSON query requests carry a natural-language question plus an optional `conversationId`; responses carry the agent's answer plus any returned `conversationId` when the selected provider supports conversational state.

### Key Technologies

- **.NET 10** — target framework
- **ASP.NET Core** — web host and endpoint mapping
- **AG-UI** — standard protocol adapter for remote agent clients
- **Summerdawn.Evelyn** — all query and service logic

## Architecture

This is an ASP.NET Core minimal API that uses fluent host configuration and endpoint mapping to expose Evelyn's query service over HTTP. `Program.cs` keeps the route registrations visible at the composition root, while `QueryEndpointHandlers` owns the JSON request and response handling. AG-UI owns the streaming transport for the named query agent.

### Agent Protocol Endpoints

`POST /api/agent` exposes the named query agent through AG-UI SSE. It executes the agent directly and does not route through `QueryService` or replace the existing query endpoints.

When an AG-UI client sends a thread ID other than a Foundry `conv_*` ID, the API creates a Foundry Project conversation and replaces that thread ID with the provider-managed ID. Subsequent requests using the returned `conv_*` thread ID resume the same conversation.

The agent middleware anonymizes `execute_sql` activity to the safe `database_query` name with empty arguments and a fixed completion status. SQL statements, database rows, and provider reasoning never appear in AG-UI output.

### AG-UI Requests And Events

`POST /api/agent` returns AG-UI `text/event-stream` events. A request contains a client-generated thread and run ID plus the latest user message:

```json
{
  "runId": "...",
  "messages": [
    { "id": "...", "role": "user", "content": "Who did I email last week?" }
  ]
}
```

The dashboard handles `TEXT_MESSAGE_CONTENT` deltas incrementally and maps safe `execute_sql` tool events to “Checking the database” and “Got database results.” SQL, tool arguments, database rows, provider reasoning, and raw provider events are not exposed to clients. Each event ends with the normal SSE blank-line delimiter.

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

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.
