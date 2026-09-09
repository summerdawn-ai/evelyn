# Summerdawn.Evelyn.DevHarness

Minimal CLI validation surface for Evelyn's internal services.

## Overview

An intentionally thin command-line harness that exposes Evelyn's pipeline and agent services for manual validation and ad-hoc inspection. It maps generic string arguments onto typed core service calls without carrying any business logic of its own.

### Key Technologies

- **.NET 10** — target framework
- **System.CommandLine** — command-line parsing and invocation

## Usage

All commands are invoked through `evelyn-dev <command> [--arguments ...] [--settings <path>] [--no-default-settings] [--verbose]`. Positional optional arguments use `null` as a placeholder to skip a value in the middle of the list. All commands accept `--settings <path>`, `--no-default-settings`, and `--verbose`.

If you want to run the harness in isolation, create a separate settings file in a separate folder, set `Evelyn:DataDirectory` to that folder, and pass the file through `--settings`. That makes the harness use a separate `raw.db`, `derived.db`, `shared.db`, and `app.db` set for the test run.

```bash
# no arguments
evelyn-dev convert

# arguments plus settings and verbose
evelyn-dev enrich-interaction --arguments "interaction-id" --settings "%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json" --verbose

# null placeholder to skip the optional filter while still supplying later arguments
evelyn-dev import-microsoft --arguments calendar null "subject, start, end" 2025-01-01T00:00:00Z 2025-06-01T00:00:00Z
```

### Database Setup

| Command | Arguments | Description |
|---|---|---|
| `create-db-raw` | `[path]` | Create `raw.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-derived` | `[path]` | Create `derived.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-shared` | `[path]` | Create `shared.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-app` | `[path]` | Create `app.db` at the configured default path or an override; fails if the target file already exists |

### Import

Import commands stream connector pages directly into `raw.db` and track run state in the `Run` table. Each command logs the run identifier on completion so it can be used to resume a faulted run.

| Command | Arguments | Description |
|---|---|---|
| `import-microsoft` | `<contacts\|email\|calendar> [filter] [select] [start-date-time-utc] [end-date-time-utc]` | Full Microsoft import: stream all pages for the resource into `raw.db`; `filter` and `select` apply to full imports, `start-date-time-utc`/`end-date-time-utc` override the calendar window, and calendar defaults to a 20-year window ending today UTC |
| `import-microsoft-incremental` | `<contacts\|email\|calendar> [from-timestamp-utc]` | Incremental Microsoft import: derive a baseline from the last completed run, or from `from-timestamp-utc` when supplied; calendar falls back to a 30-day overlap window |
| `import-microsoft-resume` | `<contacts\|email\|calendar> [resume-run-id]` | Resume the latest `Running` or `Faulted` Microsoft run, or the run identified by `resume-run-id` |
| `import-linkedin` | `<connections\|inbox>` | Full LinkedIn import: stream all pages for the resource into `raw.db` |
| `import-linkedin-incremental` | `<inbox> [from-timestamp-utc]` | Incremental LinkedIn inbox import: derive a baseline from the last completed run, or from `from-timestamp-utc` when supplied; connections are not supported for incremental mode |
| `import-linkedin-resume` | `<connections\|inbox> [resume-run-id]` | Resume the latest `Running` or `Faulted` LinkedIn run, or the run identified by `resume-run-id` |

### Conversion

These commands always use the database files resolved from `Evelyn:DataDirectory`; to point Evelyn at a different database set, change that configured data directory instead of passing a database-path argument.

| Command | Arguments | Description |
|---|---|---|
| `convert` | — | Run the full deterministic conversion pipeline |
| `convert-microsoft` | `<contacts\|email\|calendar>` | Run conversion for one Microsoft resource |
| `convert-linkedin` | `<connections\|inbox>` | Run conversion for one LinkedIn resource |

### Refinement

These commands always use the database files resolved from `Evelyn:DataDirectory`; to point Evelyn at a different database set, change that configured data directory instead of passing a database-path argument.

| Command | Arguments | Description |
|---|---|---|
| `enrich-interactions` | — | Batch interaction enrichment |
| `enrich-interaction` | `<interaction-id>` | Enrich one interaction |
| `enrich-contacts` | — | Batch contact enrichment |
| `enrich-contact` | `<contact-id>` | Enrich one contact |
| `deduplicate-contacts` | — | Batch contact deduplication |
| `deduplicate-contact` | `<identity-id>` | Resolve one unresolved identity |
| `rollup-contacts` | — | Run the LinkedIn-timed attribution prepass for contacts with new visible candidate events, then batch contact rollup over attribution outcomes and contacts with newer visible participation evidence |
| `rollup-contact` | `<contact-id>` | Roll up one contact |
| `attribute-contact` | `<contact-id>` | Single-item validation hook for the attribution worker to inspect inferred first-meeting links without running full batch rollup |

### Query and Agents

| Command | Arguments | Description |
|---|---|---|
| `query` | `"<natural-language question>" [conversationId]` | Run a natural-language question against the derived graph and print a readable answer plus any returned `conversationId` |
| `run-agent` | `<agent-key> <prompt...>` | Resolve a configured agent by key, create a fresh session, and print the model response text for the supplied prompt |
| `load-linkedin-profile` | `"<profile-url>"` | Fetch a LinkedIn profile through the cache-backed client and print JSON; returns a cached row when present and only calls the live connector when the Apify connector is configured |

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

The DevHarness uses [.NET Configuration providers](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration) to load settings from multiple sources in a specific order, with later sources overriding earlier ones:

1. **Embedded default settings** - Built-in defaults embedded in the application, unless skipped with `--no-default-settings`
2. **Content-directory settings files** - Settings files provided by the host, when present
3. **Application-data settings file** - `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`, if present
4. **Environment variables** - System or process environment variables
5. **Explicit settings files** - Additional settings files specified with the `--settings` option, in argument order
6. **Verbose logging settings** - Embedded logging settings, when `--verbose` is specified

### File Logging

File logging is disabled by default. To enable it without adding a command-line switch, set `Logging:File:LogLevel:Default` to `Information`, `Warning`, or another desired level in the application-data settings file, an explicit `--settings` file, or an environment variable. Each run that emits an enabled log entry gets a timestamped file such as `evelyn-2026-08-09T15-13-19.8860000+02-00.log` in the `Logs` subdirectory of Evelyn's configured data directory. Karambolo creates that directory only when the first enabled log entry is written. The default data directory is `%LOCALAPPDATA%\Summerdawn.ai\Evelyn`, but `Evelyn:DataDirectory` can point elsewhere. Set `Logging:File:OutputDirectory` to override the logs directory. The default filename can be overridden with Karambolo's normal `Logging:File:Files` setting, for example `{ "Files": [ { "Path": "custom.log" } ] }`. This uses the lightweight, dependency-free Karambolo Microsoft logging provider; it intentionally does not add custom retention or rotation behavior.

## Development

- Keep `Program.cs` limited to command registration, configuration loading, and service setup.
- Keep `CommandHandler` as a thin adapter from raw argument positions to typed core service calls.
- Put import/download orchestration, run creation/resume logic, and HTTP client wiring in `Summerdawn.Evelyn`, not in the harness.
- Prefer extending core services over growing command-specific logic in the dev harness.
