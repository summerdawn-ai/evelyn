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

# run-agent
# first argument is the agent key, remaining arguments form the prompt

evelyn-dev run-agent --arguments query "Who did I email last week?"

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
# always uses the configured raw.db / derived.db under Evelyn:DataDirectory

evelyn-dev convert

# enrich-interactions
# always uses the configured raw.db / derived.db / shared.db under Evelyn:DataDirectory

evelyn-dev enrich-interactions

# enrich-interaction
# first argument is the derived interaction id

evelyn-dev enrich-interaction --arguments "interaction-id"

# enrich-contacts
# always uses the configured raw.db / derived.db / shared.db under Evelyn:DataDirectory

evelyn-dev enrich-contacts

# enrich-contact
# first argument is the derived contact id

evelyn-dev enrich-contact --arguments "contact-id"

# deduplicate-contacts
# always uses the configured derived.db under Evelyn:DataDirectory

evelyn-dev deduplicate-contacts

# deduplicate-contact
# first argument is the unresolved contact identity id

evelyn-dev deduplicate-contact --arguments "identity-id"

# attribute-contact
# first argument is the derived contact id

evelyn-dev attribute-contact --arguments "contact-id"

# rollup-contacts
# batch path runs LinkedIn-timed attribution first, then contact rollup

evelyn-dev rollup-contacts

# rollup-contact
# first argument is the derived contact id

evelyn-dev rollup-contact --arguments "contact-id"

# download-linkedin

evelyn-dev download-linkedin --arguments <resource> [output] [continue-from]

# download-microsoft

evelyn-dev download-microsoft --arguments <resource> [output] [filter] [select] [start] [end] [continue-from]

# import-linkedin

evelyn-dev import-linkedin --arguments [export-dir]

# import-microsoft

evelyn-dev import-microsoft --arguments [export-dir]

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
- `convert`, `enrich-interactions`, `enrich-interaction`, `enrich-contacts`, `enrich-contact`, `deduplicate-contacts`, `deduplicate-contact`, `attribute-contact`, `rollup-contacts`, `rollup-contact`, and `query` run directly against the core services rather than calling the HTTP API.
- `rollup-contacts` first runs the LinkedIn-timed attribution prepass for contacts that have not yet been rolled up, then runs normal contact rollup over contacts with newer visible participation evidence.
- `attribute-contact` is the single-item validation hook for the attribution worker when you want to inspect inferred first-meeting links without running full batch rollup.
- `run-agent` resolves any configured agent by key, creates a fresh session, and prints the model response text for the supplied prompt.
- `import-linkedin`, `import-microsoft`, `convert`, `enrich-interactions`, `enrich-interaction`, `enrich-contacts`, `enrich-contact`, `deduplicate-contacts`, `deduplicate-contact`, `attribute-contact`, `rollup-contacts`, and `rollup-contact` always use the database files resolved from `Evelyn:DataDirectory`; to point Evelyn at a different database set, change that configured data directory instead of passing a database-path argument to the command.
- `load-linkedin-profile` resolves the cache-backed LinkedIn profile client, so it will return a cached row when present and only call the live connector when the Apify connector is configured.
- All commands accept `--settings <path>` and `--verbose`.

## Development

- Keep `Program.cs` limited to command registration, configuration loading, and service setup.
- Keep `CommandHandler` as a thin adapter from raw argument positions to typed core service calls.
- Put import/download orchestration, run creation/resume logic, and HTTP client wiring in `Summerdawn.Evelyn`, not in the harness.
- Prefer extending core services over growing command-specific logic in the dev harness.
