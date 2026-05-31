# Evelyn

Evelyn is an ambient, agent-native relationship intelligence layer — passively enriching your relationship graph from LinkedIn, email, calendars, and contacts, then making it queryable through natural language. The name is a reference to John Evelyn, the famous English diarist.

## Overview

Evelyn aggregates raw data from LinkedIn, Outlook email and calendar, and contacts into a local SQLite relationship graph, then exposes that graph through a natural-language query agent. It is designed to run quietly in the background without requiring active CRM maintenance.

For background on goals, capabilities, and the competitive landscape see [docs/VISION.md](docs/VISION.md). For concrete end-user scenarios see [docs/USECASES.md](docs/USECASES.md). The enrichment pipeline from raw ingest to queryable graph is described in [docs/PIPELINE.md](docs/PIPELINE.md).

### Features

- **Natural-language queries** — ask questions about your contacts and interactions in plain English; the agent translates them to SQL and returns a formatted answer
- **Passive enrichment** — raw data is imported once and progressively enriched into a clean relationship graph without manual CRM work
- **Two-database design** — raw ingest data (`raw.db`) is kept separate from the enriched query graph (`clean.db`); they can be cross-queried via SQLite `ATTACH`
- **Local-first and private** — all data stays on your machine; no cloud sync
- **Agent-native** — the query endpoint is an HTTP API suitable for use as an MCP tool or from any agent framework

## Repository Structure

- [src](src/)
  - [Summerdawn.Evelyn](src/Summerdawn.Evelyn/README.md) — Core library: query agent, ingest orchestration, and service registration
  - [Summerdawn.Evelyn.Database](src/Summerdawn.Evelyn.Database/README.md) — SQLite database definitions and repositories for `raw.db` and `clean.db`
  - [Summerdawn.Evelyn.Api](src/Summerdawn.Evelyn.Api/README.md) — Minimal ASP.NET Core host exposing `POST /api/query`
  - [Summerdawn.Evelyn.Dashboard](src/Summerdawn.Evelyn.Dashboard/README.md) — Blazor WebAssembly chat interface
  - [Summerdawn.Evelyn.DevHarness](src/Summerdawn.Evelyn.DevHarness/README.md) — CLI development tool (`evelyn-dev`)
- [tools](tools/) — Standalone import tools (LinkedIn DMA downloader, Microsoft Graph importer)
- [docs](docs/) — Background reference: [VISION.md](docs/VISION.md), [PIPELINE.md](docs/PIPELINE.md), [USECASES.md](docs/USECASES.md)

## Development

### Prerequisites

- .NET 10 SDK
- An [OpenRouter](https://openrouter.ai) API key (or any compatible OpenAI-API endpoint)

### Build

```bash
dotnet build src/
```

### Local data directory

All per-user runtime data lives in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\`:

| File | Purpose |
|---|---|
| `raw.db` | Raw ingest database (contacts, emails, calendar, LinkedIn) |
| `clean.db` | Enriched query database used by the agent |
| `appsettings.json` | Local configuration overrides (API keys, endpoint, etc.) |

### Configuration and API keys

Both the API and the DevHarness automatically load `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` as the first configuration source. Place API keys and setting overrides there without touching any file tracked by Git.

A minimal `appsettings.json` for running against OpenRouter looks like:

```json
{
  "Evelyn": {
    "Agent": {
      "ApiKey": "sk-or-..."
    }
  }
}
```

Alternatively, set the `OPENROUTER_API_KEY` environment variable — the configuration chain falls back to it automatically.

| Config key | Default | Description |
|---|---|---|
| `Evelyn:DatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db` | Path to the enriched query database |
| `Evelyn:Agent:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the AI agent endpoint |
| `Evelyn:Agent:ApiKey` | *(none)* | API key; falls back to `OPENROUTER_API_KEY` env var |

### Running the DevHarness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Type a natural-language question at the prompt and press Enter. See [`src/Summerdawn.Evelyn.DevHarness/README.md`](src/Summerdawn.Evelyn.DevHarness/README.md) for all available commands.

### Running the API

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

### Running the Dashboard

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Start the API first, then the Dashboard. Open the URL printed to the console and enter a question.

## Design decisions

Significant design decisions and their rationale are recorded in [`NOTES.md`](NOTES.md).
