# Summerdawn.Evelyn

Core library containing Evelyn's business logic: import, conversion, refinement, orchestration, agent definitions, clients, and DI registration. Other runnable projects compose this library rather than duplicating workflow logic.

## Overview

The core library is organized around the pipeline stages described in [docs/PIPELINE.md](../../../docs/PIPELINE.md). Each stage owns its workers, processors, and persistence boundary, with shared helpers and orchestration entry points composing them into a runnable pipeline. Agent definitions are embedded resources loaded by a factory, and all external clients (Microsoft, LinkedIn, Apify) are abstracted behind interfaces so the pipeline stages stay transport-agnostic.

### Project Structure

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

### Key Technologies

- **.NET 10** — target framework
- **Microsoft.Agents.AI / Microsoft.Agents.AI.OpenAI** — agent framework and OpenAI-compatible client
- **Microsoft.Graph** — Microsoft Graph download client
- **Entity Framework Core** (via `Summerdawn.Evelyn.Database`) — derived and shared database access

## Key Namespaces

### Agents

The agent layer is infrastructure, not workflow orchestration. See [docs/AGENTS.md](../../../docs/AGENTS.md).

- `AIAgentFactory` loads embedded `agents.json` definitions, resolves each agent's configured type through `Evelyn:Agents:Types`, and creates named agents
- `ChatClientFactory` resolves agent types to named providers and models, normalizes provider endpoints, and creates the concrete chat client for either chat-completions or responses-style providers
- Some agents can continue conversations through provider-managed server-side sessions on supported providers such as Microsoft Foundry.
- Prompts are embedded markdown resources under `Agents\Prompts`
- The query agent's `execute_sql` tool runs against `EvelynDerivedDbContext` through the shared read-only SQL helper, and query-facing reads should go through `InteractionForQuery` / `ParticipationForQuery`

### Clients

Owns external and cache-backed client abstractions. All clients are registered behind interfaces so pipeline stages stay transport-agnostic.

- `MicrosoftGraphPageClient` streams Microsoft Graph pages using continuation-token paging; `MicrosoftGraphAuthenticationHandler` injects the OAuth bearer token for each request
- `LinkedInDmaPageClient` streams LinkedIn Member Data Portability API pages using offset-cursor paging; `LinkedInDmaAuthenticationHandler` injects the OAuth bearer token for each request
- `ILinkedInProfileClient` abstracts public LinkedIn profile lookups; `CachingLinkedInProfileClient` is the default implementation that checks `shared.db` before calling the live connector; `ApifyLinkedInProfileClient` and `LinkdApiLinkedInProfileClient` are the concrete live implementations

### Import

Owns the direct-import workers that stream connector pages into `raw.db`. See the Import stage in [docs/PIPELINE.md](../../../docs/PIPELINE.md#import-stage).

- `ImportService` routes direct-import calls to the appropriate provider worker
- `MicrosoftImportWorker` streams Microsoft Graph pages into `raw.db` one page at a time, committing each page and its checkpoint together in a single transaction
- `LinkedInImportWorker` streams LinkedIn DMA pages into `raw.db` with the same page-per-transaction checkpoint pattern; accounts for the DMA API's offset-only paging and error-signaled end-of-data
- `MicrosoftImportDetails` / `LinkedInImportDetails` are the serializable checkpoint shapes stored in the `Run.DetailsJson` column
- `ImportMode` controls worker initialization (`Full`, `Incremental`, or `Resume`); `ImportRunState` tracks the run lifecycle (`Running`, `Completed`, `Faulted`)

### Conversion

Owns the deterministic conversion pipeline from `raw.db` to `derived.db`. See the Conversion stage in [docs/PIPELINE.md](../../../docs/PIPELINE.md#conversion-stage).

- `MicrosoftContactConversionWorker` / `MicrosoftContactConversionProcessor` convert one raw Microsoft contact into a source-backed contact aggregate
- `LinkedInConnectionConversionWorker` / `LinkedInConnectionConversionProcessor` create the standalone LinkedIn identity row for one raw connection
- `MicrosoftEmailConversionWorker` / `MicrosoftEmailConversionProcessor` convert one split email conversation window into a derived interaction
- `LinkedInConversationConversionWorker` / `LinkedInConversationConversionProcessor` convert one split LinkedIn conversation window into a derived interaction
- `MicrosoftEventConversionWorker` / `MicrosoftEventConversionProcessor` convert one raw calendar event into a derived interaction with deterministic participations
- `MicrosoftEmailConversationSplitter` / `LinkedInConversationSplitter` group raw messages into inactivity-bounded conversation windows

### Refinement

Owns refinement on top of the derived graph. See the Refinement stage in [docs/PIPELINE.md](../../../docs/PIPELINE.md#refinement-stage).

- `InteractionEnrichmentWorker` / `InteractionEnrichmentProcessor` enrich one interaction with summaries, attributes, and filtering flags
- `InteractionFilteringProcessor` applies deterministic relevance filtering before enrichment
- `InteractionPromptBuilder` and the `EmailInteractionPromptBuilder`, `LinkedInInteractionPromptBuilder`, and `EventInteractionPromptBuilder` specializations assemble the per-source prompt payloads
- `ContactEnrichmentWorker` / `ContactEnrichmentProcessor` enrich one contact with canonical details, objective summaries, structured attributes, and profile-excerpt notes
- `ContactDeduplicationWorker` / `ContactDeduplicationProcessor` resolve one unresolved identity via attach/promote/delete decisions
- `ContactAttributionWorker` / `ContactAttributionProcessor` attribute eligible LinkedIn contacts to a plausible first-meeting event
- `ContactRollupWorker` / `ContactRollupProcessor` roll one contact up from its visible interactions and participation provenance

### Orchestration

Owns the stage entry points and long-running coordinators.

- `ConversionService` rebuilds the derived graph by orchestrating the conversion workers.
- `RefinementService` runs refinement workers over derived interactions and contacts.
- `ImportService` dispatches direct provider imports by delegating to `MicrosoftImportWorker` or `LinkedInImportWorker`.
- `QueryService` wraps the query agent and runs natural-language questions against the derived database, resuming continued conversations through the returned `conversationId`.
- `AdminService` returns read-only per-table database counts and refinement queue statistics for harness/admin inspection.

### Helpers

Owns shared contact/identity helpers and heuristics used across import, conversion, and refinement. Extension-method-only types are omitted.

- `ContactManager` / `IContactManager` — canonical contact matching and identity resolution used by conversion and refinement
- `IdentityHelper` / `IdentityHeuristics` — deterministic identity matching heuristics shared across stages
- `InteractionFilter` / `IInteractionFilter` — provider-neutral deterministic relevance filtering for converted interactions
- `InteractionHelper` — shared interaction construction and matching utilities
- `UserIdentityHelper` / `IUserIdentityHelper` — self-identity filtering driven by `Evelyn:User` configuration

## Configuration

All settings live under the `Evelyn` key.

### Core Settings

| Key | Default | Description |
|---|---|---|
| `Evelyn:DataDirectory` | `%LOCALAPPDATA%\Summerdawn.ai\Evelyn` | Base directory for `raw.db`, `derived.db`, `shared.db`, and local `appsettings.json` |
| `Evelyn:Refinement:MaxConcurrentWorkers` | `6` | Maximum number of concurrent interaction/contact refinement workers while derived-db writes stay serialized |

Do not put `%LOCALAPPDATA%` in JSON for `Evelyn:DataDirectory` — configuration does not expand it. Leave the key unset to use the built-in default or set an absolute path.

### Agent Settings

Agent settings route each embedded agent type to a named provider and model, then define the provider endpoint details themselves.

| Key | Default | Description |
|---|---|---|
| `Evelyn:Agents:Types` | `{}` | Agent-type routing table that maps each embedded agent type to a named provider plus model or deployment name and optional reasoning effort |
| `Evelyn:Agents:Providers` | `{}` | Named provider configurations keyed by provider name; each entry defines `Type`, `BaseUrl`, and `ApiKey` |

`Evelyn:Agents:Types` maps each stable agent `Type` from `agents.json` to a provider key, model, and optional reasoning effort, and `Evelyn:Agents:Providers` defines each named provider endpoint with `Type`, `BaseUrl`, and `ApiKey`. The supported provider endpoint types are `Chat` and `Responses`, and `ChatClientFactory` normalizes either a provider root URL or a full `/chat/completions` or `/responses` URL before creating the OpenAI client.

### User Settings

User settings define the local self-identity filters used by import, conversion, and refinement.

| Key | Default | Description |
|---|---|---|
| `Evelyn:User:EmailAddresses` | `[]` | Global self-email filters used by helper-based conversion and refinement logic |
| `Evelyn:User:Names` | `[]` | Global self-name filters used to suppress user-owned mention candidates |
| `Evelyn:User:ProfileUrls` | `[]` | Global self-LinkedIn-profile filters used to suppress user-owned participants |

### Connector Settings

Connector settings provide credentials and endpoint values for the external systems Evelyn reads from or enriches against.

| Key | Default | Description |
|---|---|---|
| `Evelyn:Connectors:Microsoft:TenantId` | *(none)* | Microsoft connector tenant ID |
| `Evelyn:Connectors:Microsoft:UserId` | *(none)* | Microsoft connector user ID |
| `Evelyn:Connectors:Microsoft:ClientId` | *(none)* | Microsoft connector client ID |
| `Evelyn:Connectors:Microsoft:ClientSecret` | *(none)* | Microsoft connector client secret |
| `Evelyn:Connectors:LinkedIn:UserId` | *(none)* | LinkedIn connector user ID |
| `Evelyn:Connectors:LinkedIn:AccessToken` | *(none)* | LinkedIn connector access token |
| `Evelyn:Connectors:Apify:BaseUrl` | `https://api.apify.com/v2/acts` | Apify actor API base URL |
| `Evelyn:Connectors:Apify:LinkedInProfileActor` | `harvestapi~linkedin-profile-scraper` | Apify actor name |
| `Evelyn:Connectors:Apify:ApiKey` | *(none)* | Apify API key |
