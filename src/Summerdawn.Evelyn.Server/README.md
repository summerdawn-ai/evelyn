# Summerdawn.Evelyn.Server

User-facing command-line host for running and operating Evelyn.

## Overview

A command-line interface that hosts Evelyn API and dashboard, runs the pipeline, and provides setup and management functionality.

### Key Technologies

- **.NET 10** — target framework
- **DotMake.CommandLine** — attribute-based command-line parsing and invocation

### Project Structure

```text
Summerdawn.Evelyn.Server/
├── Commands/           # commands
│   ├── Configuration/  # config commands
│   ├── Pipeline/       # import and refinement commands
│   └── Handlers/       # command orchestration
├── DependencyInjection/ # service-provider and web-host setup
├── Helpers/             # configuration, interval, and port helpers
├── Program.cs           # application entry point
└── ServerFeatures.cs    # API and dashboard feature selection
```

## Usage

### Init

Initialize the default local data directory, including missing databases and a minimal settings file:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- init
```

To initialize a specific directory, pass `--directory`. Existing databases and `appsettings.json` are left unchanged:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- init --directory C:\EvelynData
```

When initialization uses `--directory`, supply `--settings C:\EvelynData\appsettings.json` to subsequent commands, for example:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve --settings C:\EvelynData\appsettings.json
```

### Config

Manage the external settings file with non-interactive commands. Configuration mutations use the default local application-data settings file unless one `--settings <path>` argument identifies another file. Mutating commands reject more than one `--settings` value.

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- config provider add OpenRouter --type chat --base-url https://openrouter.ai/api/v1 --api-key <secret>
dotnet run --project src/Summerdawn.Evelyn.Server -- config connector add microsoft --user-id mailbox@example.com --credential CredentialType:ClientSecretCredential TenantId:<tenant> ClientId:<client> ClientSecret:<secret>
dotnet run --project src/Summerdawn.Evelyn.Server -- config connector update linkedin --access-token <secret> --resources Inbox --interactionMaxAge 2021-01-01T00:00:00Z
dotnet run --project src/Summerdawn.Evelyn.Server -- config user update --email-addresses me@example.com %@example.com --names "Example User"
```

Provider, agent, and connector resources support `list`, `show`, `add`, `update`, and `remove` as applicable. Agent roles also support `add` and `remove` so a no-default-settings deployment can define its own roles. `show` and `list` redact API keys, access tokens, and all credential values.

### Health

Verify all configured providers and connectors without importing or changing data:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- health
```

Verify one configured integration:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- health provider Foundry
dotnet run --project src/Summerdawn.Evelyn.Server -- health connector microsoft
dotnet run --project src/Summerdawn.Evelyn.Server -- health agent pipeline
```

Missing optional connectors are reported as not configured during aggregate health checks. A named health check fails when its target is absent, incomplete, or cannot authenticate.

### Pipeline

Run one import-and-conversion cycle for all configured connectors, or select one connector:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- import
dotnet run --project src/Summerdawn.Evelyn.Server -- import --connector Microsoft
```

`import` repeats immediately, then every 15 minutes by default. Supply `--interval PT30M` to change the cadence; `--once` runs only one cycle and cannot be combined with `--interval`. Import workers use their existing incremental behavior and fall back to a full initial import when no completed baseline exists. LinkedIn incremental runs download all pages and filter records locally.

Run one ordered refinement pass, or repeat it at an interval:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- refine
dotnet run --project src/Summerdawn.Evelyn.Server -- refine --interval PT30M
```

`refine` repeats immediately, then every 15 minutes by default. Supply `--interval PT30M` to change the cadence; `--once` runs one pass. `serve` hosts the API and dashboard without running the pipeline.

### Serve

Run the API and dashboard on one host:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve
```

Run only one surface:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve api
dotnet run --project src/Summerdawn.Evelyn.Server -- serve dashboard --api http://localhost:5002/
```

The Server starts at port `5002` and selects the next available port when no `--port` is supplied. An explicit port fails if it is already in use:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- serve --port 1234
```

`serve` serves the dashboard and API from the same origin, so the dashboard uses relative API URLs and remains compatible with reverse proxies and Cloudflared tunnels. `serve dashboard` requires `--api` because its API is hosted by a separate process.

Supply an explicit configuration file with `--settings <path>`. The Server reports the selected listening URL and the discovered API endpoints after startup.

### Run

Serve the API and dashboard while continuously running the pipeline:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- run
```

`run` starts at port `5002` and selects the next available port when no `--port` is supplied. The pipeline repeats every 15 minutes by default; supply `--interval PT30M` to change the cadence. Supply an explicit configuration file with `--settings <path>`.

### Ask

Ask the local assistant, or continue a conversation using the ID in the logged response:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- ask "Who did I meet last week?"
```

For follow-ups, use the conversation id from a previous response:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- ask "What else happened then?" --conversation-id "conv_..."
```

To ask a designated remote Evelyn instance, set the remote A2A endpoint and authentication in the same session:

```bash
export Evelyn__Remote__Endpoint="https://evelyn.example/api/a2a"
export Evelyn__Remote__Authentication__Mode=ApiKey
export Evelyn__Remote__Authentication__ApiKey="<remote-api-key>"

dotnet run --project src/Summerdawn.Evelyn.Server -- ask "Who knows Sam?" --remote
```

To ask an already configured federation peer, refer to it by name. The peer must be configured locally and accessible at its federation A2A endpoint:

```bash
dotnet run --project src/Summerdawn.Evelyn.Server -- ask "Who works in AI?" --peer Nathan
```

## Configuration

Evelyn settings live under the `Evelyn` key and are documented in the corresponding section of the [Core project README](../Summerdawn.Evelyn/README.md#configuration).

### Configuration Precedence

The server uses [.NET Configuration providers](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration) to load settings from multiple sources in a specific order, with later sources overriding earlier ones:

1. **Embedded default settings** - Built-in defaults embedded in the application, unless skipped with `--no-default-settings`
2. **Content-directory settings files** - Settings files provided by the host, when present
3. **Application-data settings file** - `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present and no explicit settings files are supplied
4. **Explicit settings files** - Additional settings files specified with the `--settings` option, in argument order
5. **Environment variables** - System or process environment variables
6. **Verbose logging settings** - Embedded logging settings, when `--verbose` is specified

### File Logging

File logging is disabled by default. To enable it, set `Logging:File:LogLevel:Default` to `Information`, `Warning`, or another desired level. The configured output directory is created automatically if file logging is enabled, and each run that emits an enabled log entry gets a timestamped file such as `evelyn-2026-08-09T15-13-19.8860000+02-00.log` in the `Logs` subdirectory of Evelyn's configured data directory. The default data directory is `%LOCALAPPDATA%\Summerdawn.ai\Evelyn`, but `Evelyn:DataDirectory` can point elsewhere. Set `Logging:File:OutputDirectory` to override the logs directory. The default filename can be overridden with Karambolo's normal `Logging:File:Files` setting, for example `{ "Files": [ { "Path": "custom.log" } ] }`. This uses the lightweight, dependency-free Karambolo Microsoft logging provider; it intentionally does not add custom retention or rotation behavior.
