# Summerdawn.Evelyn.DevHarness

Minimal CLI validation surface for Evelyn's internal services.

## Overview

An intentionally thin command-line harness that exposes Evelyn's pipeline and agent services for manual validation and ad-hoc inspection. It maps generic string arguments onto typed core service calls without carrying any business logic of its own.

### Key Technologies

- **.NET 10** — target framework
- **System.CommandLine** — command-line parsing and invocation

## Usage

All commands are invoked through `evelyn-dev <command> [--arguments ...] [--settings <path>] [--verbose]`. Positional optional arguments use `null` as a placeholder to skip a value in the middle of the list. All commands accept `--settings <path>` and `--verbose`.

```bash
# no arguments
evelyn-dev convert

# arguments plus settings and verbose
evelyn-dev enrich-interaction --arguments "interaction-id" --settings "%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json" --verbose

# null placeholder to skip an optional argument
evelyn-dev download-microsoft --arguments calendar null null null 2025-01-01 2025-06-01
```

### Database Setup

| Command | Arguments | Description |
|---|---|---|
| `create-db-raw` | `[path]` | Create `raw.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-derived` | `[path]` | Create `derived.db` at the configured default path or an override; fails if the target file already exists |
| `create-db-shared` | `[path]` | Create `shared.db` at the configured default path or an override; fails if the target file already exists |

### Download

Downloads are stored under `<output>\Microsoft\<configured-user>\...` or `<output>\LinkedIn\<configured-user>\...`. `output` defaults to `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\Export` for Microsoft and `.\export\linkedin` for LinkedIn. If you used a custom export root, pass it back through `output` so the harness looks in the same place.

| Command | Arguments | Description |
|---|---|---|
| `download-microsoft` | `<contacts\|email\|calendar> [output] [filter] [select] [start] [end]` | Download a Microsoft Graph resource; calendar ignores `filter` (the command fails if one is supplied) and defaults to a 20-year window ending today UTC, sliced into 5-year requests |
| `download-microsoft-incremental` | `<contacts\|email\|calendar> [output]` | Reuse the newest completed Microsoft run with a new last-modified cutoff; calendar uses a 30-day overlap window instead of a filter |
| `download-microsoft-resume` | `<contacts\|email\|calendar> [output] [run-name]` | Resume the latest or a specified Microsoft run |
| `download-linkedin` | `<connections\|inbox> [output]` | Download a LinkedIn resource |
| `download-linkedin-resume` | `<connections\|inbox> [output] [run-name]` | Resume the latest or a specified LinkedIn run |

### Import

`export-dir` defaults to `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\Export`. When no run name is provided, the latest run for the selected resource is imported; when one is provided, it must match the folder name to import. Import only reads the configured connector account folder for that source system.

| Command | Arguments | Description |
|---|---|---|
| `import-microsoft` | `<contacts\|email\|calendar> [export-dir] [run-name]` | Import a Microsoft export into `raw.db` |
| `import-linkedin` | `<connections\|inbox> [export-dir] [run-name]` | Import a LinkedIn export into `raw.db` |
| `import-direct-microsoft` | `<contacts\|email\|calendar> [full [filter] [select] [start-utc] [end-utc], incremental [from-timestamp-utc], or resume [resume-run-id]]` | Download and import Microsoft pages directly into `raw.db` while persisting run progress in `Run`; full mode mirrors the legacy Microsoft download request shape except for `output` |
| `import-direct-linkedin` | `<connections\|inbox> [full\|incremental\|resume] [resume-run-id] [from-timestamp-utc]` | Download and import LinkedIn pages directly into `raw.db` while persisting run progress in `Run` |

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
| `rollup-contacts` | — | Run the LinkedIn-timed attribution prepass for contacts not yet rolled up, then batch contact rollup over contacts with newer visible participation evidence |
| `rollup-contact` | `<contact-id>` | Roll up one contact |
| `attribute-contact` | `<contact-id>` | Single-item validation hook for the attribution worker to inspect inferred first-meeting links without running full batch rollup |

### Query and Agents

| Command | Arguments | Description |
|---|---|---|
| `query` | `"<natural-language question>"` | Run a natural-language question against the derived graph |
| `run-agent` | `<agent-key> <prompt...>` | Resolve a configured agent by key, create a fresh session, and print the model response text for the supplied prompt |
| `load-linkedin-profile` | `"<profile-url>"` | Fetch a LinkedIn profile through the cache-backed client and print JSON; returns a cached row when present and only calls the live connector when the Apify connector is configured |

## Development

- Keep `Program.cs` limited to command registration, configuration loading, and service setup.
- Keep `CommandHandler` as a thin adapter from raw argument positions to typed core service calls.
- Put import/download orchestration, run creation/resume logic, and HTTP client wiring in `Summerdawn.Evelyn`, not in the harness.
- Prefer extending core services over growing command-specific logic in the dev harness.
