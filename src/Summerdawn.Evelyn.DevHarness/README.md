# Summerdawn.Evelyn.DevHarness

## Overview

Minimal CLI validation surface for Evelyn's internal services.

## Architecture

- The dev harness is intentionally thin.
- It does not expose rich command-specific option models.
- `Program.cs` only registers commands, shared options, and service setup.
- `CommandHandler` maps raw `string[]` arguments into the core services.
- `--settings` and `--verbose` are command options, not root options.

## Usage

```text
# query
# first argument is the natural-language question

evelyn-dev query --arguments "Who did I email last week?"

# create-db-raw
# optional first argument overrides the target path

evelyn-dev create-db-raw
evelyn-dev create-db-raw --arguments "C:\Data\raw.db"

# create-db-derived

evelyn-dev create-db-derived
evelyn-dev create-db-derived --arguments "C:\Data\derived.db"

# create-db-shared

evelyn-dev create-db-shared
evelyn-dev create-db-shared --arguments "C:\Data\shared.db"

# convert
# optional first argument overrides the raw database path

evelyn-dev convert
evelyn-dev convert --arguments "C:\Data\raw.db"

# enrich
# optional first argument overrides the raw database path used for snapshot loading

evelyn-dev enrich
evelyn-dev enrich --arguments "C:\Data\raw.db"

# download-linkedin

evelyn-dev download-linkedin --arguments <resource> [output] [continue-from]

# download-microsoft

evelyn-dev download-microsoft --arguments <resource> [output] [filter] [select] [start] [end] [continue-from]

# import-linkedin

evelyn-dev import-linkedin --arguments [export-dir] [db-path]

# import-microsoft

evelyn-dev import-microsoft --arguments [export-dir] [db-path]

# load-linkedin-profile
# fetches via the cache-backed LinkedIn profile client and prints JSON

evelyn-dev load-linkedin-profile --arguments "https://www.linkedin.com/in/joshuaashton"
```

Resources:

- LinkedIn: `Connections`, `Inbox`
- Microsoft: `Contacts`, `Email`, `Calendar`

### Command Behavior

- `create-db-raw`, `create-db-derived`, and `create-db-shared` use the configured default paths when no override is supplied.
- The create commands fail if the target file already exists.
- `convert`, `enrich`, and `query` run directly against the core services rather than calling the HTTP API.
- `load-linkedin-profile` resolves the cache-backed LinkedIn profile client, so it will return a cached row when present and only call the live connector when the Apify connector is configured.
- All commands accept `--settings <path>` and `--verbose`.

## Development

- Keep `Program.cs` limited to command registration, configuration loading, and service setup.
- Keep `CommandHandler` as a thin adapter from raw argument positions to typed core service calls.
- Put ingest orchestration, run creation/resume logic, and HTTP client wiring in `Summerdawn.Evelyn`, not in the harness.
- Prefer extending core services over growing command-specific logic in the dev harness.
