# Evelyn

Evelyn is a local-first, agent-native relationship intelligence layer. It imports raw Microsoft and LinkedIn data, builds a derived relationship graph from that source material, refines that graph with LLM-based summaries, guarded first-meeting attribution, and tags, and exposes the result through a natural-language assistant agent. Sensitive source data stays on the machine.

## Overview

### Features

- **Natural-language assistant** — ask about contacts and interactions in plain English; the assistant agent uses purpose-built tools against Evelyn's local data
- **Deterministic conversion** — source contacts, message threads, and calendar events are converted into derived contacts, interactions, and participations without LLM involvement, with obvious noise filtered out before refinement
- **Agentic refinement** — interactions and contacts are enriched in place with privacy-aware summaries, canonical contact details, reusable attributes, profile excerpts, unresolved mention identities, and guarded LinkedIn-timed first-meeting attribution through bounded parallel workers
- **External information sources** — connect optional MCP tools to provide additional data to Evelyn's enrichment and assistant agents
- **Local-first architecture** — sensitive source data stays on the machine and is deleted after refinement
- **Agent-native open-protocol access** — relationship intelligence is available through conversational interfaces and open protocols including REST, A2A, and MCP, so built-in and external agents can query Evelyn from the tools where people already work
- **Peer-to-peer federation** — ask another person's Evelyn about the relationship context they choose to share, over a restricted A2A endpoint governed by plain-language policies
- **Local conversation history** — start a chat on one device and continue it on another, even over a different protocol, by reusing the conversation ID on the same Evelyn instance

### Documentation

#### Product

- [docs/VISION.md](docs/VISION.md) — product goals and direction
- [docs/USECASES.md](docs/USECASES.md) — end-user scenarios

#### Architecture

- [docs/DATAMODEL.md](docs/DATAMODEL.md) — database graph and table catalog
- [docs/ATTRIBUTES.md](docs/ATTRIBUTES.md) — attributes and notes design
- [docs/PIPELINE.md](docs/PIPELINE.md) — pipeline stages, worker model, and execution design
- [docs/AGENTS.md](docs/AGENTS.md) — LLM agent definitions, inputs, and outputs

#### Historical

- [docs/DECISIONS.md](docs/DECISIONS.md) — append-only record of durable architecture decisions
- [docs/ANALYSIS.md](docs/ANALYSIS.md) — index of archival investigations

## Repository Structure

- `src`
  - [Summerdawn.Evelyn](src/Summerdawn.Evelyn/README.md) — core library: agents, clients, pipeline, assistant, federation, and DI registration
  - [Summerdawn.Evelyn.Database](src/Summerdawn.Evelyn.Database/README.md) — SQLite schemas and repositories for all databases
  - [Summerdawn.Evelyn.Api](src/Summerdawn.Evelyn.Api/README.md) — ASP.NET Core host
  - [Summerdawn.Evelyn.Dashboard](src/Summerdawn.Evelyn.Dashboard/README.md) — Blazor WebAssembly UI
  - [Summerdawn.Evelyn.Server](src/Summerdawn.Evelyn.Server/README.md) — user-facing CLI for hosting, setup, pipeline operations, and assistant questions
- `docs` — product and architecture reference documents
- `tests`
  - [Summerdawn.Evelyn.Tests](tests/Summerdawn.Evelyn.Tests) — tests for the core library and its feature boundaries
  - [Summerdawn.Evelyn.Database.Tests](tests/Summerdawn.Evelyn.Database.Tests) — focused tests for database behavior
  - [Summerdawn.Evelyn.Server.Tests](tests/Summerdawn.Evelyn.Server.Tests) — tests for the Server CLI and its command handlers
- `tools`
  - [Agent Evaluator](tools/Summerdawn.Evelyn.AgentEvaluator/README.md) — compare models or instructions on fictional scenarios
  - [Dev Harness](tools/Summerdawn.Evelyn.DevHarness/README.md) — CLI for testing pipeline and agent services
  - [MCP](tools/Mcp/README.md) — example servers for retrieving additional information in Evelyn

## Versioning and Releases

Evelyn is built and released using [the repository's 'release.yml' workflow](.github/workflows/release.yml). It is versioned using [Semantic Versioning](https://semver.org/).

The command-line server is published to each GitHub release as a number of standalone, self-contained binaries:

- [GitHub Releases](https://github.com/summerdawn-ai/evelyn/releases) including server binaries

Trimming and Native AOT are intentionally not enabled for these binaries yet. EF Core and reflection-based runtime behavior require substantial compatibility work, while the embedded Blazor WebAssembly payload limits the practical size reduction.

Releases for macOS are currently unavailable due to issues with packaging Blazor WebAssembly.

## Development

### Prerequisites

- .NET 10 SDK
- API keys for Chat or Responses endpoints that require them, or an Azure credential for a Foundry project

### Building from Source

```bash
dotnet build Evelyn.slnx
```

### Running the Server

The Server CLI is the main entry point for most commands, including setup, configuration, health checks, pipeline operations, asking Evelyn, and hosting the API and Dashboard:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server
```

See the [Server README](src/Summerdawn.Evelyn.Server/README.md) for more information.

For a manual run against the checked-in sample databases, see [tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md](tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md).

### Running the Dev Harness

The Dev Harness is for internal development commands:

```bash
dotnet run --project tools/Summerdawn.Evelyn.DevHarness -- --help
```

See the [Dev Harness README](tools/Summerdawn.Evelyn.DevHarness/README.md#getting-started) for more information.

For a manual run against the checked-in sample databases, see [tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md](tests/Summerdawn.Evelyn.Tests/Resources/AppData/README.md).

### Packaging and Publishing

Refer to [the repository's 'release.yml' workflow](.github/workflows/release.yml) for the exact commands used to publish the server as platform-dependent, standalone, self-contained binaries.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for contribution guidelines.

## Security

See [SECURITY.md](SECURITY.md) for security reporting guidance.

## License

This project is licensed under the Functional Source License, Version 1.1, MIT Future License (FSL-1.1-MIT). See [LICENSE.md](LICENSE.md) for details.

Each version of Evelyn becomes available under the MIT license two years after it is first made available under the FSL. The availability date for any content is the committer date of the containing Git commit, but no earlier than Evelyn’s initial publication on December 24, 2026.