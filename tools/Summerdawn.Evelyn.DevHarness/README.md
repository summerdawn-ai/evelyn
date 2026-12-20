# Summerdawn.Evelyn.DevHarness

Minimal CLI validation surface for Evelyn's internal services.

## Overview

An intentionally thin command-line harness that exposes Evelyn's pipeline and agent services for manual validation and ad-hoc inspection. It maps generic string arguments onto typed core service calls without carrying any business logic of its own.

### Key Technologies

- **.NET 10** — target framework
- **DotMake.CommandLine** — attribute-based command-line parsing and invocation

## Project Structure

```text
Summerdawn.Evelyn.DevHarness/
├── Commands/            # commands
│   └── Handlers/        # command execution
├── DependencyInjection/ # configuration, logging, and service-provider setup
├── Helpers/             # console output formatting
└── Program.cs           # application entry point
```

## Getting Started

From the repository root in PowerShell, use the .NET 10 SDK to build the CLI, add it to the current session's `PATH` and list the available commands. No database or provider credentials are required.

```powershell
$tool = 'tools\Summerdawn.Evelyn.DevHarness'
dotnet build $tool
$env:PATH = (Resolve-Path "$tool\bin\Debug\net10.0").Path + [IO.Path]::PathSeparator + $env:PATH

evelyn-dev --help
```

## Usage

All commands are invoked through `evelyn-dev <command> [--arguments ...] [--settings <path>] [--no-default-settings] [--verbose]`. Positional optional arguments use `null` as a placeholder to skip a value in the middle of the list. All commands accept `--settings <path>`, `--no-default-settings`, and `--verbose`.

If you want to run the harness in isolation, create a separate settings file in a separate folder, set `Evelyn:DataDirectory` to that folder, and pass the file through `--settings`. That makes the harness use a separate `raw.db`, `derived.db`, and `app.db` set for the test run.

```bash
# no arguments
evelyn-dev convert-microsoft --arguments email

# arguments plus settings and verbose
evelyn-dev enrich-interaction --arguments "interaction-id" --settings /path/to/EvelynData/appsettings.json --verbose

# null placeholder to skip the optional filter while supplying a select clause
evelyn-dev import-microsoft --arguments contacts null "id,displayName"
```

### Database Setup

| Command | Arguments | Description |
|---|---|---|
| `create-db-raw` | `[path]` | Create `raw.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-derived` | `[path]` | Create `derived.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-app` | `[path]` | Create `app.db` at the configured default path or an override; fails if the target file already exists |

### Import

Import commands stream connector pages directly into `raw.db`. Resume and incremental imports use only `PipelineRun` rows with `Operation` set to `Import` and `Type` matching the source table (for example, `MicrosoftEmail`). Use the logged run identifier to resume a specific faulted import.

| Command | Arguments | Description |
|---|---|---|
| `import-microsoft` | `<contacts\|email\|calendar> [filter] [select]` | Full Microsoft import: stream all pages for the resource into `raw.db`. Calendar filters use `startAtUtc gt <timestamp>` and/or `endAtUtc lt <timestamp>`; omitted bounds use the default 20-year window |
| `import-microsoft-incremental` | `<contacts\|email\|calendar> [filter] [select]` | Incremental Microsoft import: derive a baseline from the last completed import and apply the caller's filter independently; calendar imports intersect the filter window with a 30-day overlap window |
| `import-microsoft-resume` | `<contacts\|email\|calendar> [resume-run-id]` | Resume the latest `Running` or `Faulted` Microsoft run, or the run identified by `resume-run-id` |
| `import-linkedin` | `<connections\|inbox> [filter]` | Full LinkedIn import: stream all pages for the resource into `raw.db`, applying an optional client-side filter (`connectedOn` date or `sentAtUtc` timestamp) |
| `import-linkedin-incremental` | `<connections\|inbox> [filter]` | Incremental LinkedIn import: derive a baseline from the last completed import, combine it with the optional client-side filter, and download every page |
| `import-linkedin-resume` | `<connections\|inbox> [resume-run-id]` | Resume the latest `Running` or `Faulted` LinkedIn run, or the run identified by `resume-run-id` |

### Conversion

These commands always use the database files resolved from `Evelyn:DataDirectory`; to point Evelyn at a different database set, change that configured data directory instead of passing a database-path argument.

| Command | Arguments | Description |
|---|---|---|
| `convert-microsoft` | `<contacts\|email\|calendar>` | Run conversion for one Microsoft resource |
| `convert-linkedin` | `<connections\|inbox>` | Run conversion for one LinkedIn resource |

### Refinement

These commands always use the database files resolved from `Evelyn:DataDirectory`; to point Evelyn at a different database set, change that configured data directory instead of passing a database-path argument.

| Command | Arguments | Description |
|---|---|---|
| `enrich-interactions` | — | Batch interaction enrichment |
| `enrich-interaction` | `<interaction-id>` | Enrich one interaction |
| `deduplicate-contacts` | — | Batch contact deduplication |
| `deduplicate-contact` | `<identity-id>` | Resolve one unresolved identity |
| `enrich-contacts` | — | Batch contact enrichment |
| `enrich-contact` | `<contact-id>` | Enrich one contact |
| `rollup-contacts` | — | Run the LinkedIn-timed attribution prepass for contacts with new visible candidate events, then batch contact rollup over attribution outcomes and contacts with newer visible participation evidence |
| `rollup-contact` | `<contact-id>` | Roll up one contact |
| `attribute-contact` | `<contact-id>` | Single-item validation hook for the attribution worker to inspect inferred first-meeting links without running full batch rollup |

### Agent and Client Probes

| Command | Arguments | Description |
|---|---|---|
| `run-agent` | `<agent-key> <prompt...>` | Resolve a configured agent by key, create a fresh session, and print the model response text for the supplied prompt |

For assistant questions and conversation follow-ups, use the [Server CLI ask command](../../src/Summerdawn.Evelyn.Server/README.md#ask).

### Admin

| Command | Arguments | Description |
|---|---|---|
| `status` | `[refresh-seconds]` | Report status information such as database sizes and refinement queue counts; pass a refresh interval as the first positional argument to refresh repeatedly |

### Federation

Federation commands manage application-database grants and peers. Grant create and get commands deliberately print the plaintext WIP key for an administrator; grant and peer list commands do not print keys. Peer create and update validate the supplied endpoint/key against its authenticated policy endpoint before saving.

| Command | Arguments | Description |
|---|---|---|
| `federation-list-grants` | — | List share grants without API keys |
| `federation-create-grant` | `<name> <policy>` | Create a share grant and print its API key |
| `federation-get-grant` | `<id>` | Get a share grant including its API key |
| `federation-update-grant` | `<id> <name> <policy>` | Update a share grant without rotating or printing its key |
| `federation-delete-grant` | `<id>` | Delete a share grant |
| `federation-list-peers` | — | List peers without API keys |
| `federation-create-peer` | `<name> <endpoint-url> <api-key> [skip-validation]` | Create a peer, validating by default |
| `federation-update-peer` | `<id> <name> <endpoint-url> <api-key> [skip-validation]` | Update a peer, validating by default |
| `federation-delete-peer` | `<id>` | Delete a peer |

## Configuration

Evelyn settings live under the `Evelyn` key and are documented in the corresponding section of the [Core project README](../../src/Summerdawn.Evelyn/README.md#configuration).

### Configuration Precedence

The harness loads settings in the following order, with later sources overriding earlier ones:

1. **Embedded default settings** — [Server defaults](../../src/Summerdawn.Evelyn.Server/appsettings.Default.json) embedded at build time, unless skipped with `--no-default-settings`.
2. **Application-data settings file** — `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present and no explicit settings files are supplied.
3. **Explicit settings files** — Files passed with `--settings`, in argument order.
4. **Content-directory settings files** — `appsettings.json` and `appsettings.{Environment}.json` loaded by the .NET host, if present. These can override values from `--settings`.
5. **Environment variables** — System or process environment variables.
6. **Verbose logging settings** — [Harness logging overrides](appsettings.Verbose.json) embedded at build time and applied only with `--verbose`.

Relative `--settings` paths must stay within the host's content directory (normally the current working directory) or its subdirectories. Use an absolute path for files outside that directory.

## Logging

By default, Evelyn logs its main operational events and API requests, as defined by the .NET logging configuration embedded in the application. The default settings keep application messages at `Information` and suppress external messages below `Warning`.

### Verbose Logging

Use `--verbose` to enable more detailed logging. The verbose settings are equivalent to:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Summerdawn.Evelyn": "Debug",
      "LoggingAgent": "Trace"
    }
  }
}
```

### File Logging

File logging is disabled by default. To enable it, configure the `Logging` section of your application settings file to set the desired log level, for example:

```json
{
  "Logging": {
    "File": {
      "LogLevel": {
        "Default": "Information"
      },
      "OutputDirectory": "C:\\Logs\\Evelyn"
    }
  }
}
```

The output directory is optional; when omitted, logs are written to the `Logs` subdirectory of Evelyn's data directory. The directory is created automatically when file logging is enabled.

Log files are created with timestamped names such as `evelyn-2026-10-03T16-00-00.0000000+02-00-0.log`, and a new file is created once the default maximum size of 10 MB per file is reached. The default filename can be overridden with Karambolo's normal `Logging:File:Files` setting, for example `{ "Files": [ { "Path": "custom-<counter>.log" } ] }`, and the maximum file size can be overridden by setting `Logging:File:MaxFileSize`.

This uses the lightweight, dependency-free Karambolo Microsoft logging provider; it intentionally does not add custom retention or rotation behavior.
