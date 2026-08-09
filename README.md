# Evelyn

Evelyn is a local-first, agent-native relationship intelligence layer. It imports raw Microsoft and LinkedIn data, builds a derived relationship graph from that source material, refines that graph with LLM-based summaries, guarded first-meeting attribution, and tags, and exposes the result through natural-language query. Sensitive source data stays on the machine.

## Overview

### Features

- **Natural-language query** — ask questions about contacts and interactions in plain English; the query agent translates them to SQL against the derived graph
- **Deterministic conversion** — source contacts, message threads, and calendar events are converted into derived contacts, interactions, and participations without LLM involvement, with obvious noise filtered out before refinement
- **Agentic refinement** — interactions and contacts are enriched in place with privacy-aware summaries, canonical contact details, reusable attributes, profile excerpts, unresolved mention identities, and guarded LinkedIn-timed first-meeting attribution through bounded parallel workers
- **Local-first architecture** — sensitive source data stays on the machine
- **Shared cache boundary** — reusable public-profile cache entries live in a separate cache rather than in the raw import database or the main graph tables

### Documentation

- [docs/PIPELINE.md](docs/PIPELINE.md) — pipeline stages, worker model, and execution design
- [docs/AGENTS.md](docs/AGENTS.md) — LLM agent definitions, inputs, and outputs
- [docs/DATAMODEL.md](docs/DATAMODEL.md) — database graph and table catalog
- [docs/ATTRIBUTES.md](docs/ATTRIBUTES.md) — attributes and notes design
- [docs/VISION.md](docs/VISION.md) — product goals and direction
- [docs/USECASES.md](docs/USECASES.md) — end-user scenarios
- [NOTES.md](NOTES.md) — durable design decisions and architecture log

## Repository Structure

- `src`
  - [Summerdawn.Evelyn](src/Summerdawn.Evelyn/README.md) — core library: agents, import, conversion, refinement, query, and DI registration
  - [Summerdawn.Evelyn.App](src/Summerdawn.Evelyn.App/README.md) — shared mobile/web app core: API contract, connection state, persisted chat state, and app view-model logic
  - [Summerdawn.Evelyn.App.Maui](src/Summerdawn.Evelyn.App.Maui/README.md) — Android-first .NET MAUI mobile client
  - [Summerdawn.Evelyn.Database](src/Summerdawn.Evelyn.Database/README.md) — SQLite schemas and repositories for raw, derived, and shared databases
  - [Summerdawn.Evelyn.Api](src/Summerdawn.Evelyn.Api/README.md) — ASP.NET Core query host
  - [Summerdawn.Evelyn.Dashboard](src/Summerdawn.Evelyn.Dashboard/README.md) — Blazor WebAssembly chat UI
  - [Summerdawn.Evelyn.DevHarness](src/Summerdawn.Evelyn.DevHarness/README.md) — thin CLI validation surface
- `docs` — product and architecture reference documents
- `tests` — automated tests for the core/database code

## Development

### Prerequisites

- .NET 10 SDK
- One or more configured agent-provider API keys for the named endpoints you plan to use

### Build

```bash
dotnet build src/
```

## Configuration

The full configuration contract lives in [`src/Summerdawn.Evelyn/README.md`](src/Summerdawn.Evelyn/README.md#configuration).

## Running

### Running the Dev Harness

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness
```

Example: Run a query:

```bash
dotnet run --project src/Summerdawn.Evelyn.DevHarness -- query --arguments "Who did I email last week?"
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

### Running the MAUI App

```bash
dotnet build src/Summerdawn.Evelyn.App.Maui/Summerdawn.Evelyn.App.Maui.csproj -f net10.0-android
```

The MAUI app defaults to `http://10.0.2.2:5001/` so an Android emulator can reach the API launched locally with the repository's current development profile. On first launch it opens a dedicated connection screen, then returns to the main chat surface once the API probe succeeds.
