# Summerdawn.Evelyn.DevHarness

Minimal validation surface for internal Evelyn components.

- The dev harness is intentionally thin.
- It does **not** expose typed subcommand-specific option models.
- Each command flows through `Program.cs` into `CommandHandler`.
- Every command takes raw `string[]` input via `--arguments`.
- `--settings` and `--verbose` are command options, not root options.

## Usage

```text
# query
evelyn-dev query --arguments <question>
evelyn-dev query --arguments "Who did I email last week?"

# create-db-raw
evelyn-dev create-db-raw

# create-db-derived
evelyn-dev create-db-derived

# create-db-shared
evelyn-dev create-db-shared

# convert
evelyn-dev convert

# enrich
evelyn-dev enrich

# download-linkedin
evelyn-dev download-linkedin --arguments <resource> [output] [continue-from]
evelyn-dev download-linkedin --arguments Connections "C:\Export\LinkedIn"
evelyn-dev download-linkedin --arguments Inbox "C:\Export\LinkedIn" "C:\Export\LinkedIn\john\Inbox\2025-01-15T09-00-00"

# download-microsoft
evelyn-dev download-microsoft --arguments <resource> [output] [filter] [select] [start] [end] [continue-from]
evelyn-dev download-microsoft --arguments Contacts "C:\Export\Microsoft"
evelyn-dev download-microsoft --arguments Email "C:\Export\Microsoft" "receivedDateTime ge 2024-01-01T00:00:00Z"
evelyn-dev download-microsoft --arguments Calendar "C:\Export\Microsoft" "" "" 2020-01-01 2025-01-01

# import-linkedin
evelyn-dev import-linkedin --arguments [export-dir] [db-path]
evelyn-dev import-linkedin --arguments "C:\Export\LinkedIn" "C:\Data\raw.db"

# import-microsoft
evelyn-dev import-microsoft --arguments [export-dir] [db-path]
evelyn-dev import-microsoft --arguments "C:\Export\Microsoft" "C:\Data\raw.db"
```

Resources: `Connections`, `Inbox` (LinkedIn); `Contacts`, `Email`, `Calendar` (Microsoft).  
Optional arguments default to the standard `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\` paths.  
All commands accept `--settings <path>` and `--verbose`.

## Development

- Keep `Program.cs` limited to command registration, configuration loading, and service setup.
- Keep `CommandHandler` as a thin adapter from raw argument positions to service calls.
- Put ingest orchestration, run creation/resume logic, and HTTP client wiring in `Summerdawn.Evelyn`.
- Prefer adding or extending core ingest services and factories over growing command-specific logic in the dev harness.
- Parse raw command-line strings in `CommandHandler` and pass typed arguments into core services.
- Use the generic typed argument helpers (`GetTypedArgument<T>` / `GetOptionalTypedArgument<T>`) when adding new commands.
