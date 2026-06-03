# Evelyn

Evelyn is a local-first, agent-native relationship intelligence layer. It imports raw Outlook and LinkedIn data, converts it into a derived relationship graph, enriches that graph with LLM-based summaries and tags, and exposes the result through natural-language query.

## Overview

The active pipeline uses three local SQLite databases:

| File | Purpose |
|---|---|
| `raw.db` | Imported Outlook and LinkedIn source material |
| `derived.db` | Contacts, interactions, participations, and attributes used by convert, enrich, and query |
| `shared.db` | Reusable cache data, currently public LinkedIn profile payloads |

For background on goals and product direction see [docs/VISION.md](docs/VISION.md). For end-user scenarios see [docs/USECASES.md](docs/USECASES.md). For the pipeline itself see [docs/PIPELINE.md](docs/PIPELINE.md). For the LLM stage in more detail see [docs/ENRICHMENT.md](docs/ENRICHMENT.md).

## Features

- **Natural-language query** — ask questions about contacts and interactions in plain English; the query agent translates them to SQL against the derived graph
- **Deterministic convert stage** — source contacts, message threads, and calendar events are converted into derived contacts, interactions, and participations without LLM involvement
- **Agentic enrichment stage** — interactions and contacts are enriched in place with privacy-aware summaries, reusable topic tags, and suggested contacts
- **Local-first architecture** — sensitive source data stays on the machine in `raw.db`
- **Shared cache boundary** — reusable public-profile cache entries live in `shared.db` rather than in the raw import database or the main graph tables

`clean.db` is obsolete legacy state and is not part of the active pipeline anymore.

## Repository structure

- `src`
  - [Summerdawn.Evelyn](src/Summerdawn.Evelyn/README.md) — core library: agents, convert, enrich, query, ingest, and DI registration
  - [Summerdawn.Evelyn.Database](src/Summerdawn.Evelyn.Database/README.md) — SQLite schemas and repositories for raw, derived, and shared databases
  - [Summerdawn.Evelyn.Api](src/Summerdawn.Evelyn.Api/README.md) — ASP.NET Core query host
  - [Summerdawn.Evelyn.Dashboard](src/Summerdawn.Evelyn.Dashboard/README.md) — Blazor WebAssembly chat UI
  - [Summerdawn.Evelyn.DevHarness](src/Summerdawn.Evelyn.DevHarness/README.md) — thin CLI validation surface
- `docs` — product and architecture reference documents
- `tests` — automated tests for the core/database code

## Development

### Prerequisites

- .NET 10 SDK
- An OpenAI-compatible API key for the agent layer (OpenRouter is the current default)

### Build

```bash
dotnet build src/
```

### Local data directory

By default, runtime data lives in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\`:

| File | Purpose |
|---|---|
| `raw.db` | Raw ingest database |
| `derived.db` | Active relationship graph used by convert, enrich, and query |
| `shared.db` | Shared cache database |
| `appsettings.json` | Local configuration overrides |

### Configuration and API keys

Both the API and the dev harness automatically load `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` as the first configuration source.

Minimal example:

```json
{
  "Evelyn": {
    "Agent": {
      "ApiKey": "sk-or-..."
    },
    "Connectors": {
      "LinkedInProfile": {
        "Provider": "Apify",
        "Apify": {
          "BaseUrl": "https://api.apify.com/v2/actors/harvestapi~linkedin-profile-scraper",
          "ApiKey": "apify-..."
        }
      }
    }
  }
}
```

| Config key | Default | Description |
|---|---|---|
| `Evelyn:Enrichment:RawDatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\raw.db` | Path to the raw import database |
| `Evelyn:DerivedDatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\derived.db` | Path to the active derived graph |
| `Evelyn:SharedDatabasePath` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\shared.db` | Path to the shared cache database |
| `Evelyn:Agent:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the AI endpoint |
| `Evelyn:Agent:ApiKey` | *(none)* | API key; falls back to `OPENROUTER_API_KEY` |
| `Evelyn:Connectors:LinkedInProfile:Provider` | *(none)* | Enables a live public-profile connector when set to `Apify` |
| `Evelyn:Connectors:LinkedInProfile:Apify:BaseUrl` | *(none)* | Base actor URL for the Apify LinkedIn profile scraper |
| `Evelyn:Connectors:LinkedInProfile:Apify:ApiKey` | *(none)* | Apify API token for the LinkedIn profile scraper |

### Running the dev harness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Example: fetch one public LinkedIn profile through the cache-backed client and print the normalized JSON result:

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- load-linkedin-profile --arguments "https://www.linkedin.com/in/joshuaashton"
```

See [`src/Summerdawn.Evelyn.DevHarness/README.md`](src/Summerdawn.Evelyn.DevHarness/README.md) for the current command surface.

### Running the API

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

### Running the dashboard

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Start the API first, then the dashboard.

## Design decisions

Important design decisions and durable architecture notes live in [`NOTES.md`](NOTES.md).
