# Summerdawn.Evelyn

## Overview

Core library containing Evelyn's business logic: import, conversion, refinement, orchestration, agent definitions, clients, and DI registration. Other runnable projects compose this library rather than duplicating workflow logic.

## Architecture

```text
Summerdawn.Evelyn/
├── Agents/                # AI agent factory, embedded config, and system prompts
├── Clients/               # External/cache-backed client abstractions
├── Configuration/         # EvelynOptions and related option types
├── Conversion/            # Deterministic raw -> derived conversion helpers and builders
├── DependencyInjection/   # AddEvelynServices and related setup
├── Helpers/               # Shared contact/identity helpers and heuristics used across stages
├── Import/                # Raw-data acquisition types and import helpers
├── Orchestration/         # Pipeline services and orchestration entry points
└── Refinement/            # Interaction and contact refinement workers, processors, and Models subfolders
```

## Key Namespaces

### Agents

The agent layer is infrastructure, not workflow orchestration.

- `AIAgentFactory` loads embedded `agents.json` definitions and creates named agents.
- Prompts are embedded markdown resources under `Agents\Prompts`.
- The query agent's `execute_sql` tool runs against `EvelynDerivedDbContext` through the shared read-only SQL helper, and query-facing reads should go through `InteractionForQuery` / `ParticipationForQuery`.

### Import

Owns the raw-data acquisition pipeline.

- downloaders pull Microsoft Graph and LinkedIn data
- import services normalize that data into `raw.db`
- the import stage stops at raw storage

### Conversion

Owns the deterministic conversion pipeline from `raw.db` to `derived.db`.

`ConversionService` orchestrates the source-specific stage-two workers in dependency order:

- run the Outlook contact worker and the LinkedIn connection worker first so durable identities exist before interaction conversion
- run the email, LinkedIn conversation, and calendar-event workers, each of which loads its own raw rows and upserts one deterministic source scope
- collect run-level statistics after the workers finish

The conversion namespace is split by role:

- `*Worker` types own loading, matching, and persistence for one source scope
- `*Processor` types own deterministic row construction for that source scope
- splitters stay as source-window helpers for email and LinkedIn conversations
- `SourceReferenceCodec` and `SourceVersionDecider` centralize stable source tracking rules

Worker update policy differs by source type:

- Outlook contacts and calendar events use `SourceReference` plus `SourceVersion` to decide create vs. update vs. skip
- LinkedIn connections are append-only for now and only backfill missing source-tracking metadata on legacy rows
- Email and LinkedIn conversations stay window-based: exact windows are skipped, earlier windows may be extended, and later windows prevent overlap rather than forcing historical consolidation

Conversion updates deterministic source-owned output and re-marks the affected contact or interaction for refinement, but it preserves refinement-owned summaries, filtering flags, and rollups until the relevant refinement worker reruns.

Before conversion creates participant identities, the processors now run a provider-neutral deterministic filter over the converted interaction shape. Self-only email threads, fully automated or transactional system mail, large-audience broadcast email, anonymous `LinkedIn Member` threads, and sponsored LinkedIn inbox threads are stored as irrelevant immediately instead of consuming refinement work or creating dangling participant identities. Email conversation conversion also caps deterministic participant resolution at five meaningful external people so ordinary group threads are kept without exploding the participant graph.

Calendar-event conversion is intentionally permissive: it keeps even zero-participant events in the derived graph and leaves relevance/privacy filtering to refinement, where the agent has enough context to avoid dropping useful public events too early.

Key helpers:

- `ContactConversionProcessor`
- `ContactConversionWorker`
- `LinkedInConnectionConversionProcessor`
- `LinkedInConnectionConversionWorker`
- `ContactManager`
- `EmailConversationSplitter` / `LinkedInConversationSplitter`
- `EmailConversationConversionWorker`, `LinkedInConversationConversionWorker`, `CalendarEventConversionWorker`
- `EmailConversationConversionProcessor`, `LinkedInConversationConversionProcessor`, `CalendarEventConversionProcessor`

Internal app-owned UTC timestamps are standardized on `DateTime` / `DateTime?` in conversion, import run models, and EF-backed entities; `DateTimeOffset` is no longer used for these UTC-only values.

### Refinement

Owns refinement on top of the derived graph.

Worker types own eligibility and persistence. Processor types own the prompt/parse logic that turns one work item into a structured result.

`RefinementService`:

- queries enrichable interaction/contact IDs from `derived.db`
- creates a scope per interaction/contact worker
- reloads interaction source context from `raw.db` via `SourceReference`
- runs interaction and contact processor calls with bounded parallelism while serializing derived-db writes
- filters and enriches collated interactions
- adds deterministic participations and event-only suggested mention participations
- enriches contacts from the current derived contact, Outlook contact identity, LinkedIn profile identity, optional raw Outlook data, optional raw LinkedIn connection data, and optional shared-cache profile data into canonical contact fields, objective summaries, structured attributes, and profile-excerpt notes
- deduplicates unresolved identities by skipping unstable interaction evidence, deleting throwaway identities, and using a processor-backed attach/promote/delete decision for surviving identities
- attributes eligible unrolled LinkedIn contacts before rollup by checking identity/interactions deterministically, then asking a constrained SQL-backed agent whether one nearby calendar event is the most plausible first meeting
- rolls contacts up from visible interactions and participation provenance, including inferred-attendance confidence/evidence when present

Attribution and rollup are orchestrated together in that order because attribution only exists to improve rollup input, but they remain separate workers because attribution mutates participations while rollup produces contact-level relationship state.

`ILinkedInProfileClient` is currently wired as a cache-backed client. The live Apify HTTP client is only registered when `Evelyn:Connectors:Apify:ApiKey` is configured, so the default setup is effectively cache-only. The cache client now owns its own synchronization around the shared EF Core context, so callers can treat it as thread-safe.

### Orchestration

Owns the stage entry points and long-running coordinators.

- `ConversionService` rebuilds the derived graph by orchestrating the stage-two conversion workers.
- `RefinementService` runs refinement workers over derived interactions and contacts.
- `ImportService` imports downloaded export data into `raw.db`.
- `DownloadService` drives Microsoft Graph and LinkedIn export downloads.
- `QueryService` wraps the query agent and runs natural-language questions against the derived database.

## Configuration

All settings live under the `Evelyn` key.

| Key | Default | Description |
|---|---|---|
| `Evelyn:DataDirectory` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn` | Base directory for `raw.db`, `derived.db`, `shared.db`, and local `appsettings.json` |
| `Evelyn:Refinement:MaxConcurrentWorkers` | `6` | Maximum number of concurrent interaction/contact refinement workers while derived-db writes stay serialized |
| `Evelyn:Agents:BaseUrl` | `https://openrouter.ai/api/v1` | Base URL for the agent endpoint |
| `Evelyn:Agents:ApiKey` | *(none)* | API key for the agent endpoint |
| `Evelyn:User:EmailAddresses` | `[]` | Global self-email filters used by helper-based conversion and refinement logic |
| `Evelyn:User:Names` | `[]` | Global self-name filters used to suppress user-owned mention candidates |
| `Evelyn:User:ProfileUrls` | `[]` | Global self-LinkedIn-profile filters used to suppress user-owned participants |
| `Evelyn:Connectors:Microsoft:TenantId` | *(none)* | Microsoft connector tenant ID |
| `Evelyn:Connectors:Microsoft:UserId` | *(none)* | Microsoft connector user ID |
| `Evelyn:Connectors:Microsoft:ClientId` | *(none)* | Microsoft connector client ID |
| `Evelyn:Connectors:Microsoft:ClientSecret` | *(none)* | Microsoft connector client secret |
| `Evelyn:Connectors:LinkedIn:UserId` | *(none)* | LinkedIn connector user ID |
| `Evelyn:Connectors:LinkedIn:AccessToken` | *(none)* | LinkedIn connector access token |
| `Evelyn:Connectors:Apify:BaseUrl` | `https://api.apify.com/v2/acts` | Apify actor API base URL |
| `Evelyn:Connectors:Apify:LinkedInProfileActor` | `harvestapi~linkedin-profile-scraper` | Apify actor name |
| `Evelyn:Connectors:Apify:ApiKey` | *(none)* | Apify API key |

Local overrides go in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json`.

`EvelynOptions` mirrors the full `Evelyn` configuration surface, including `Evelyn:Refinement`.

Do not put `%LOCALAPPDATA%` in JSON for `Evelyn:DataDirectory` — configuration does not expand it. Leave the key unset to use the built-in default, set an absolute path, or override it with `Evelyn__DataDirectory`.

Import, conversion, and refinement all resolve `raw.db`, `derived.db`, and `shared.db` from `Evelyn:DataDirectory` through DI. To point Evelyn at a different database set, change that configured data directory instead of passing database paths into the core services.

## Running

The core pipeline commands surfaced by the dev harness are:

- `download-microsoft`
- `import-microsoft`
- `download-linkedin`
- `import-linkedin`
- `create-db-raw`
- `create-db-derived`
- `create-db-shared`
- `convert`
- `enrich-interactions`
- `enrich-interaction`
- `enrich-contacts`
- `enrich-contact`
- `run-agent`
- `deduplicate-contacts`
- `deduplicate-contact`

`import-microsoft` and `import-linkedin` take a resource name as their first argument; Microsoft accepts `Contacts`, `Email`, or `Calendar`, and LinkedIn accepts `Connections` or `Inbox`. A third optional argument can select a specific run folder name; otherwise the latest matching run is imported. Import only reads the configured account folder for the relevant connector. Microsoft calendar downloads default to a fixed 20-year window ending at the end of today UTC when both dates are omitted, and the downloader slices that range into 5-year requests. `download-microsoft-resume` and `download-linkedin-resume` resume the latest or specified run folder name for a selected resource.
- `attribute-contact`
- `rollup-contacts`
- `rollup-contact`
- `query`

## Dependencies

- **Summerdawn.Evelyn.Database** — raw, derived, and shared repository abstractions and implementations
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — agent framework
- **Microsoft.Graph** — Microsoft Graph download client
