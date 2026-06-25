# Evelyn

Evelyn is a local-first, agent-native relationship intelligence layer. It imports raw Outlook and LinkedIn data, builds a derived relationship graph from that source material, refines that graph with LLM-based summaries, guarded first-meeting attribution, and tags, and exposes the result through natural-language query. Sensitive source data stays on the machine in `raw.db`; the derived graph lives in `derived.db`; reusable cache data such as public LinkedIn profiles lives in `shared.db`.

## Overview

### Features

- **Natural-language query** — ask questions about contacts and interactions in plain English; the query agent translates them to SQL against the derived graph
- **Deterministic conversion** — source contacts, message threads, and calendar events are converted into derived contacts, interactions, and participations without LLM involvement; obviously worthless mail and anonymous/sponsored LinkedIn inbox noise are now filtered before refinement so they do not create dangling identities or consume agent work, while event filtering stays permissive enough to avoid dropping useful public events too early
- **Agentic refinement** — interactions and contacts are enriched in place with privacy-aware summaries, canonical contact details, reusable attributes, profile excerpts, unresolved mention identities, and guarded LinkedIn-timed first-meeting attribution through bounded parallel workers
- **Local-first architecture** — sensitive source data stays on the machine in `raw.db`
- **Shared cache boundary** — reusable public-profile cache entries live in `shared.db` rather than in the raw import database or the main graph tables

### Documentation

- [docs/PIPELINE.md](docs/PIPELINE.md) — pipeline stages, worker model, and execution design
- [docs/AGENTS.md](docs/AGENTS.md) — LLM agent definitions, inputs, and outputs
- [docs/DATAMODEL.md](docs/DATAMODEL.md) — database graph and table catalog
- [docs/ATTRIBUTES.md](docs/ATTRIBUTES.md) — attributes and notes design
- [docs/VISION.md](docs/VISION.md) — product goals and direction
- [docs/USECASES.md](docs/USECASES.md) — end-user scenarios
- [docs/WIP.md](docs/WIP.md) — temporary working architecture notes
- [NOTES.md](NOTES.md) — durable design decisions and architecture log

## Repository Structure

- `src`
  - [Summerdawn.Evelyn](src/Summerdawn.Evelyn/README.md) — core library: agents, import, conversion, refinement, query, and DI registration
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

## Configuration

By default, runtime data lives in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\`:

| File | Purpose |
|---|---|
| `raw.db` | Raw import database |
| `derived.db` | Active relationship graph used by conversion, refinement, and query |
| `shared.db` | Shared cache database |
| `appsettings.json` | Local configuration overrides |

Both the API and the dev harness load `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` by default.

Global self-identity filters can be configured with `Evelyn:User:EmailAddresses`, `Evelyn:User:Names`, and `Evelyn:User:ProfileUrls`.

The full configuration contract lives in [`src/Summerdawn.Evelyn/README.md`](src/Summerdawn.Evelyn/README.md#configuration).

## Running

### Running the Dev Harness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Example: fetch one public LinkedIn profile through the cache-backed client and print the normalized JSON result:

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- load-linkedin-profile --arguments "https://www.linkedin.com/in/joshuaashton"
```

Run any configured agent by key against a prompt:

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- run-agent --arguments query "Who did I email last week?"
```

See [`src/Summerdawn.Evelyn.DevHarness/README.md`](src/Summerdawn.Evelyn.DevHarness/README.md) for the current command surface.

### Running the API

```bash
dotnet run --project src/Summerdawn.Evelyn.Api
```

### Running the Dashboard

```bash
dotnet run --project src/Summerdawn.Evelyn.Dashboard
```

Start the API first, then the dashboard.
