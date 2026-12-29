# Evelyn

Evelyn is a local-first, agent-native relationship intelligence layer and assistant. It imports raw Microsoft and LinkedIn data, builds a relationship graph from that source material, refines that graph with LLM-based summaries, guarded first-meeting attribution, and tags, and exposes the result through a natural-language assistant agent. Sensitive source data stays on the machine.

## Overview

### Features

- **Natural-Language Assistant**: Ask questions and have ongoing conversations about your contacts and interactions in plain English. The assistant agent uses purpose-built tools to query Evelyn's relationship graph.
- **Automatic Relationship Enrichment**: Evelyn combines information from email, calendars, and other connected sources to infer how you know people and how strong those relationships are.
- **Searchable Interaction History**: Look back across messages and meetings to recall what you discussed with someone and how your relationship evolved.
- **Peer-to-Peer Federation**: Ask another person's Evelyn about the relationship context they choose to share with you. What you can access is governed by plain-language policies they define.
- **External Information Sources**: Connect optional MCP tools to give Evelyn's agents access to additional data.
- **Privacy and Control**: You choose where to run Evelyn and which model to use. Evelyn stores your relationship graph locally and keeps raw records only as long as needed for processing.
- **Agent-Native Open-Protocol Access**: Built-in and external agents can query Evelyn through conversational interfaces and open protocols including REST, A2A, and MCP.
- **Cross-Platform**: Run Evelyn locally on Windows or Linux, with standalone builds for x64 and Arm64.
- **Fair Source**: Evelyn is free to use for private and non-competing business use, and each version becomes open source under the MIT license after two years.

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
  - [Summerdawn.Evelyn.Dashboard](src/Summerdawn.Evelyn.Dashboard/README.md) — embedded HTML, CSS and TypeScript UI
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

Trimming and Native AOT are intentionally not enabled for these binaries yet. EF Core and reflection-based runtime behavior require substantial compatibility work.

macOS is outside the current release matrix. See the [dashboard packaging report](docs/analysis/2026-12-29-dashboard.md) for cross-publish results and testing limits.

## Development

### Prerequisites

- .NET 10 SDK
- API keys for Chat or Responses endpoints that require them, or an Azure credential for a Foundry project

### Building from Source

```bash
dotnet build Evelyn.slnx
```

The first build uses NuGet and jsDelivr to [build the dashboard](src/Summerdawn.Evelyn.Dashboard/README.md#development). No Node.js or npm installation is required.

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