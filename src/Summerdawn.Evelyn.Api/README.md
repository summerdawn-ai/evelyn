# Summerdawn.Evelyn.Api

## Overview

Minimal ASP.NET Core host that exposes the Evelyn query agent over HTTP. All business logic lives in `Summerdawn.Evelyn`; this project is a thin composition root and endpoint mapping.

## Configuration

Local settings are loaded automatically from `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`. See the [repository README](../../README.md) for the configuration reference.

## Running

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

The API listens on `http://localhost:5000` by default (configurable in `Properties/launchSettings.json`).

### Endpoint

```
POST /api/query
Content-Type: application/json

{ "question": "Who have I emailed most in the last month?" }
```

Response:

```json
{ "answer": "..." }
```

### Example

```bash
curl -s -X POST http://localhost:5000/api/query \
  -H "Content-Type: application/json" \
  -d '{"question":"Who did I email last week?"}'
```

## Dependencies

- **Summerdawn.Evelyn** — all query and service logic; the API project contains no business logic of its own.

## Development

- Keep `Program.cs` as a pure composition root: endpoint mapping, configuration loading, service registration, and CORS policy only.
- Add business logic and new services to `Summerdawn.Evelyn`, not here.
