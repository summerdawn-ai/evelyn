# Design Notes

Running log of non-obvious design decisions so we remember why things are the way they are.

## Solution

- **Split by responsibility, not by every deployment permutation** — keep shared product
  logic centralized and split projects only where the boundary is real.
  - **`Summerdawn.Evelyn`** — main product library for query, ingest, enrich, sync,
    agents, hosted services, and shared configuration. Keep it as one assembly for now,
    with folders and namespaces such as `Summerdawn.Evelyn.Agents`,
    `Summerdawn.Evelyn.Services`, `Summerdawn.Evelyn.Configuration`, and
    `Summerdawn.Evelyn.Data`, to avoid premature `Core` / `Abstractions` project churn.
  - **`Summerdawn.Evelyn.Database`** — separate data boundary that owns SQL files,
    entities, and repository implementations. Keep it separate because it is already a
    natural encapsulation boundary and keeps SQL as a first-class part of the codebase.
  - **`Summerdawn.Evelyn.Database.SqlServer`** — future provider-specific SQL Server
    implementation for the multi-user deployment, keeping the same broad repository shape
    where supported while swapping the storage engine through DI.
  - **`Summerdawn.Evelyn.Api`** — query-facing HTTP adapter. Keep it as a runnable
    project, but also keep reusable composition code in-project so the standalone server
    can reference it instead of duplicating endpoint wiring.
  - **`Summerdawn.Evelyn.Mcp`** — MCP adapter with the same dual role as the API
    project: runnable on its own, but also referenceable by the standalone server.
  - **`Summerdawn.Evelyn.Dashboard`** — separate UI project because Blazor-specific
    dependencies and frontend concerns are a real boundary even when the standalone server
    hosts it.
  - **`Summerdawn.Evelyn.Server`** — the main `evelyn` executable and standalone
    composition root. It owns `serve` plus CLI commands for continuity with existing
    projects.
- **`Summerdawn.Evelyn.DevHarness`** — thin developer-facing wrapper over the real
  libraries for ad-hoc testing and diagnostics.
- **Dev harness parses, core stays typed** — `Summerdawn.Evelyn.DevHarness` owns raw
  string coercion from `--arguments`, while `Summerdawn.Evelyn` services expose
  normal typed APIs that do not know the harness exists.
- **Standalone vs multi-user, not local vs cloud** — the same standalone stack may run on
  a local machine, a VM, or a container; the real architectural split is between a
  single-user standalone deployment and a shared multi-user cloud deployment.
- **No checked-in solution file** — `Evelyn.slnx` was removed because keeping the project
  list and virtual folders in sync with the repo was needless maintenance. Building
  `src\` directly with `dotnet build` / `dotnet test` is enough.

## Core

### Microsoft Downloader

- **No Graph SDK** — using a plain `HttpClient` with a custom `GraphAuthenticationHandler`
  that acquires a Bearer token via `ClientSecretCredential` (OAuth client credentials flow).
  The SDK would bring in a large dependency tree and hide the HTTP details we care about.
- **`$top=200`, not `odata.maxpagesize`** — the `Prefer: odata.maxpagesize` header is
  silently ignored on standard Graph endpoints; it only works on delta endpoints. We use
  `$top` as a query parameter instead.
- **Immutable IDs** — every request includes `Prefer: IdType="ImmutableId"` so item IDs
  stay stable across exports and are safe to use as database keys.
- **Page files, not item files** — each API response page is saved as a single compact JSON
  file (`page-NNNNNN-<timestamp>.json`). Splitting into per-item files is deferred to a
  separate processing step so the downloader stays simple and fast.
- **Resumable runs** — `run.json` records `nextLink` and the last completed page number.
  `--continue-from <runFolder>` reads that state and picks up in a new timestamped
  subfolder, continuing page numbering from where the previous run left off.
- **Resilience** — `Microsoft.Extensions.Http.Resilience` with 20 retries, exponential
  backoff (5 s base, 5 min cap, jitter), honouring `Retry-After` headers. Designed to
  survive sustained 429 bursts (e.g. leave running over lunch).
- **Default `$select`** — each resource has a curated default field set; pass `--select` to
  override. All resources support `--filter` with a standard OData expression to narrow results.
- **Microsoft contacts include `personalNotes` by default** — contact exports now request the
  Graph `personalNotes` field so handwritten notes survive into the raw export and SQLite ingest.
- **`changeKey` for incremental change detection** — Graph items carry a `changeKey` property
  (an opaque version token, similar to an ETag) that changes whenever an item is modified.
  Storing it allows a future partial re-import to skip unchanged items or flag updated ones for
  reprocessing. Applicable to calendar events today; contacts will follow the same pattern.

- **Calendar uses `calendarView` for bounded history windows** — Graph
  `/users/{id}/calendar/calendarView` expands recurring series into occurrences and exceptions
  within the requested time range, which is a better fit for interaction-history backfills
  than `/events`.
- **Calendar requires `--start` and `--end`; `--filter` is also supported** — `calendarView`
  is range-defined, so a time window is mandatory. An optional `--filter` OData expression can
  narrow results further within the window.
- **On `calendarView`, `createdDateTime` and `lastModifiedDateTime` are selectable** —
  contrary to older Microsoft documentation, both properties work fine and are included in
  the default `$select`.
- **Maximum window is 1825 days** — Graph rejects requests spanning more than 1825 days.
  For full-history backfills, run the tool in consecutive 5-year chunks, e.g.
  `--start 1999-09-13 --end 2004-09-11`, `--start 2004-09-11 --end 2009-09-10`, etc.
  Items that span a chunk boundary appear in both responses; `INSERT OR REPLACE` in the
  importer deduplicates them by `event_id`. Chunking is currently the caller's responsibility;
  automatic 5-year chunking may be added to the tool itself once we're past the prototype stage.

### LinkedIn Downloader

- **Bearer token only** — LinkedIn's Member Data Portability API uses a long-lived access
  token; there is no token-refresh flow implemented. Regenerate the token if it expires.
- **Pagination follows `rel=next` links exclusively** — LinkedIn's `paging.count` and
  `paging.total` fields are unreliable (see `LinkedInDownloader.cs` for a full explanation
  of the API's unusual behaviour). The only correct termination signal is a 404 response.
- **`start` is a page index, not an item offset** — do not multiply by `count`. The API
  stores data as fixed-size (~802 KB) JSON blobs; page item counts vary accordingly.
- **Domains supported**: `CONNECTIONS` (`--connections`) and `INBOX` (`--messages`).
  Other domains exist in the DMA API but are not needed for this project.
- **`UserId` for folder naming only** — the LinkedIn user ID from settings is used solely
  to construct the output path (`<output>/<userId>/Connections|Inbox/...`). It is never
  sent in an API request.

### AI agent layer design

- **Microsoft Agent Framework (MAF), not Semantic Kernel** — MAF (`Microsoft.Agents.AI` /
  `Microsoft.Agents.AI.OpenAI` 1.7.0) is the current Microsoft abstraction for agentic
  patterns. The key call chain is:
  `new OpenAIClient(...)` → `.GetChatClient(model)` → `.AsIChatClient()` → `.AsAIAgent(instructions, name, tools)`
  `agent.CreateSessionAsync()` maintains per-session history; `agent.RunAsync(message, session)` runs one turn.
  MAF handles the tool-call loop automatically — it detects when the LLM returns a tool-call
  response, invokes the registered C# function, and feeds the result back in the same `RunAsync` call.

- **`AsIChatClient()` bridge is essential** — `AsAIAgent()` expects `IChatClient` from
  `Microsoft.Extensions.AI`, not OpenAI's `ChatClient`. The `.AsIChatClient()` extension
  method (provided by `Microsoft.Extensions.AI.OpenAI`, pulled in transitively by
  `Microsoft.Agents.AI.OpenAI`) bridges the two. Do **not** add an explicit `OpenAI`
  package reference — MAF already pins `OpenAI 2.10.0` and adding it causes a NU1605
  downgrade warning.

- **`AIAgentFactory` (singleton) + domain services (scoped)** — `AgentService` does too much:
  it owns OpenAI client construction, agent definition, session lifecycle, and query execution
  all at once. Instead: `AIAgentFactory` is a singleton responsible for reading agent definitions
  and constructing `AIAgent` instances; scoped domain services (e.g. `QueryService`) own
  the session and shape the input/output for their specific use case.

- **`AIAgentFactory` named for what it creates** — the factory is named `AIAgentFactory` (not
  `AgentFactory`) because it creates `AIAgent` instances — the concrete class from the Microsoft
  Agent Framework.

- **Agent definitions in `agents.json` (embedded resource)** — agent configuration (key,
  description, model, system prompt, tool list) lives in `Summerdawn.Evelyn/Agents/agents.json`,
  compiled into the assembly as an embedded resource. System prompts can be inline
  (`"SystemPrompt": "..."`) or in a separate file referenced by filename (`"SystemPromptFile": "query-system-prompt.md"`),
  loaded from the same `Agents/` embedded resource folder. This keeps agent config version-controlled
  and visible as plain files without requiring a runtime file path. The `Name` field from Pergamon
  is omitted — agents here are not registered in a remote service (Azure Foundry), so only `Key` is needed.

- **Model defined per agent in `agents.json`, not in app settings** — each agent entry carries
  its own `"Model"` field. There is no global fallback model in app settings. A future enhancement
  will allow per-key model overrides in app settings (resolved at `CreateAsync` time via `IOptions`)
  so operators can swap models for specific agents without changing the embedded config.

- **Tool registration via `AIFunctionFactory.Create`** — the `execute_sql` tool is a plain
  async `Task<string>` local function that closes over the injected repository abstraction.
  `AIFunctionFactory.Create` wraps it into an `AIFunction : AITool` that MAF passes to the LLM
  as a JSON schema-described function.

- **Tools defined in code, composed in `agents.json`** — tool implementations are a private
  `static readonly Dictionary<string, Func<IServiceProvider, AIFunction>>` on `AIAgentFactory`.
  Each agent definition in `agents.json` declares which tool keys it uses (`"Tools": ["execute_sql"]`).
  This lets multiple agents share the same tool implementation while keeping agent config data-driven.

- **`IServiceProvider` passed to `CreateAsync`** — `IAIAgentFactory.CreateAsync(key, scopedServices)`
  receives the caller's scoped `IServiceProvider`. Each tool factory lambda resolves exactly what
  it needs from that scope (e.g. `IEvelynCleanRepository` for `execute_sql`). This way the singleton
  factory never holds scoped dependencies, and agents that need different services (a client, a
  different repository, etc.) are fully self-describing in their tool lambdas.

- **`AIAgent` is testable via `IChatClient`** — `AIAgent` is a concrete MAF class with no
  interface, but it is constructed from `IChatClient` (a `Microsoft.Extensions.AI` interface)
  via `.AsAIAgent(...)`. Tests can therefore mock `IChatClient`, pass it through `.AsAIAgent()`,
  and get a real `AIAgent` back — or mock `IAIAgentFactory` entirely to return a pre-configured
  agent. Both seams are available: mock the factory for coarse `QueryService` unit tests, mock
  `IChatClient` for fine-grained tool-call loop tests.

- **Repository abstraction is narrow and storage-agnostic** — the agent-facing repository
  surface intentionally centers on `ExecuteQueryAsync(sql)`. This decouples agent services
  from SQLite specifically while still allowing provider-specific implementations underneath.

- **Main product library as the shared dependency** — agent services, repositories, and
  related domain code live in shared code so the Dashboard, Server, Dev Harness, API, and
  MCP layers can all compose the same behavior.

- **DI extension method `AddEvelynServices(IConfiguration)`** — follows the MCPifier
  pattern: a single call in `Program.cs` registers everything. Internally it binds
  `Evelyn:Agent:*` config and adds a `PostConfigure` fallback that reads `OpenRouter:ApiKey`
  so the existing local `appsettings.json` (which uses that key name) works without changes.

- **Schema as embedded Markdown resource** — the enriched DB schema and query tips are
  embedded in `Prompts/agent-system-prompt.md` and loaded at startup. This keeps the
  schema description version-controlled alongside the code and avoids a runtime database
  introspection call on every request.

- **Scoped agent-facing services and scoped repositories** — browser circuits, API
  requests, CLI invocations, and future multi-user contexts should each resolve their own
  scoped service graph. The repository follows the same lifecycle
  convention as EF Core `DbContext`: one instance per scope (per browser circuit in Blazor Server,
  per request in API contexts). It should not be a singleton because connection pooling, transactions,
  and future multi-tenancy all assume per-scope lifetime. The repository interface is named
  `IEvelynCleanRepository` (not `IEvelynQueryRepository`) because it is the general data-access
  abstraction for Evelyn — raw SQL execution is one method among potentially many, not the
  defining characteristic of the interface.

- **`Summerdawn.Evelyn` is the main shared product library** — query, ingest, enrich,
  sync, agents, and hosted-service code live in one assembly for now and are separated by
  namespaces until a real split is needed.

## Database

### SQLite ingest

- **SQLite over SQL Server Compact / LocalDB** — SQLite is embedded, file-based, actively
  maintained, cross-platform, and requires no service installation. SQL Server Compact is
  effectively dead, and LocalDB still pulls in SQL Server-specific tooling/runtime
  assumptions that are unnecessary for a standalone prototype.
- **Database path in LocalAppData** — in standalone local deployments the raw ingest database
  lives at
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\raw.db` and the clean query database lives at
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db`, so both behave like per-user application
  state rather than repo data.
- **SQL treated as a first-class language** — each table or FTS object lives in its own
  `.sql` file under `src/Summerdawn.Evelyn.Database/Raw/sql/` or `Clean/sql/`, and
  `schema.json` in each subfolder defines the exact execution order for database creation.
- **Schema-driven initialization** — the database library loads `schema.json` plus embedded
  SQL resources and executes them idempotently. This keeps schema definition in SQL while
  avoiding a separate database-project build step.
- **Hybrid relational + raw JSON model** — hot query fields are promoted into indexed scalar
  columns, while full source payloads are preserved in `raw_json` for traceability and
  future model iterations.
- **Contacts import is replace-on-rerun** — before replaying Microsoft contact export runs, the
  importer clears the `contacts` table so deleted contacts disappear from the raw database instead
  of lingering from older export snapshots.
- **Helper tables for repeated participants** — email recipients and calendar attendees are
  normalized into `email_participants` and `calendar_attendees` so filtering by sender,
  recipient, or attendee stays index-friendly. SQLite has JSON functions, but array
  membership queries are a worse fit for the access patterns we already know we need.
- **FTS only where it helps** — FTS5 indexes are used for email and calendar subjects rather
  than full message bodies, keeping search useful without inflating the prototype
  unnecessarily.
- **Plain SQL is the agent-facing default** — for Copilot-authored code and in-app agent tool
  use, direct SQLite queries are less error-prone than adding Dapper or LINQ-to-DB on top.
- **Importer as reusable CLI, not ad-hoc scripts** — the import path is a .NET command-line
  tool (`Summerdawn.Evelyn.Importer`) so the ingest process is repeatable, testable, and
  ready to evolve into a user-runnable local setup later.

- **`Summerdawn.Evelyn.Database` stays separate** — it owns SQL files, entities, and
  repository implementations for both the raw and clean databases, so it is a natural
  project boundary instead of an artificial layer.
- **Shared repository shape, provider-specific behavior** — standalone uses SQLite,
  while the future multi-user deployment can swap in SQL Server through DI. Unsupported
  raw-data operations may remain provider-specific and throw where they do not make
  sense.
- **Two separate SQLite files over schema prefixes** — SQLite does not support native
  schemas or owners. Rather than using table-name prefixes (e.g. `raw_contacts`) or a
  single monolithic file, the project uses two separate `.db` files: `raw.db` for ingested
  source data and `clean.db` for the enriched query graph. SQLite `ATTACH DATABASE` is
  available for cross-database joins when needed (e.g. finding emails whose senders are not
  yet in the clean contacts table), and cross-db queries with indexes perform acceptably
  for this use case.
- **Raw vs clean split rationale** — `raw.db` holds verbatim source data (contacts, emails,
  calendar, LinkedIn) and is append-friendly and reproducible. `clean.db` holds the
  enriched, deduplicated relationship graph that the AI agent queries. Keeping them separate
  maintains a clean data boundary, lets both databases evolve independently, and makes it
  easy to wipe and rebuild `clean.db` without touching raw imports.
- **Clean schema source of truth is the live database** — the clean schema is derived from
  the actual live `clean.db` (formerly `evelyn.enriched.db`) and the agent's
  `query-system-prompt.md`, not the old `create_enrichment_db.py` Python script, which is
  now superseded. The Python script and the live database had diverged; the live DB is
  authoritative.
- **`SqliteManifestRepository` base class** — both `SqliteEvelynRawRepository` and
  `SqliteEvelynCleanRepository` inherit from this shared abstract base, which provides
  `CreateAsync`, `MigrateAsync`, and `OpenConnection`. Embedded SQL resources are resolved
  using each subclass's namespace so `Raw/` and `Clean/` resources stay isolated without
  any path configuration.

## Server

- **`Summerdawn.Evelyn.Server` is the standalone composition root** — it is the project
  that serves the standalone user experience and composes dashboard, API, MCP, and hosted
  services against the standalone database.
- **One executable serves and runs commands** — `evelyn serve` runs the standalone stack,
  while CLI commands such as query, ingest, enrich, and sync should also live here for
  continuity with existing projects and with the MCPifier-style command surface.
- **Remote mode is a first-class CLI path** — commands should be able to switch from
  in-process standalone services to remote API calls (for example via `--remote`) so the
  same CLI can front either a local standalone instance or a user-hosted standalone
  deployment.
- **Standalone can be local or remote** — deployment location changes auth, URLs, and
  exposure, but not the fact that it is still the same single-user standalone server
  shape.

## API

- **Minimal routing, not controllers** — the API is a thin adapter over services; each
  endpoint delegates straight to a service method. Controllers add ceremony and discovery
  magic that only pays off when you have many grouped resources with many actions. Minimal
  routing is clearer, has less overhead, and can be migrated incrementally if the endpoint
  count grows significantly.
- **API surface is query-only** — ingest and enrich happen exclusively in the Server through
  scheduled hosted services. The API only exposes what the Dashboard and mobile app need:
  querying, asking agents, creating reminders, and managing widgets. It does not expose raw
  data or pipeline control endpoints.

## Dashboard

- **Blazor Server (not WASM + separate Web API)** — Blazor Server renders on the server and
  uses SignalR for DOM updates, eliminating the need for a separate HTTP API layer between
  the frontend and the agent service. The entire server-side stack is one process, which is
  simpler to deploy and debug during the MVP phase. WASM is better suited once you need
  offline capability or true CDN-hosted frontend deployment.
- **`@bind:event="oninput"` for the chat textarea** — the default `@bind` uses `onchange`,
  which only fires on blur, leaving `inputText` empty until the user clicks away. Using
  `oninput` keeps the bound field in sync as the user types, so the Send button enable/disable
  state and Ctrl+Enter submission work correctly.
- **Local `appsettings.json` loaded automatically** — the Dashboard's `Program.cs` prepends
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` to the configuration chain, so the
  same local credentials file used by the DevHarness and other tools is picked up without
  any extra environment variables or CLI flags.
- **Dashboard stays separate from the main product library** — Blazor dependencies,
  static assets, and UI concerns justify their own project even when the standalone
  server hosts the dashboard.
- **Switched to Blazor WASM + separate API** — the Dashboard is now a standalone WebAssembly
  app that calls `Summerdawn.Evelyn.Api` over HTTP. This is the right shape for standalone
  remote deployments and the future mobile app, both of which need the same API surface
  without being co-hosted with the server process.

## Dev Harness

- **Dev harness commands are intentionally thin and loosely typed** — `Summerdawn.Evelyn.DevHarness`
  keeps `Program.cs` as a one-line-per-command registry with shared `--arguments`, `--settings`,
  and `--verbose` options. Each command method on `CommandHandler` parses its own raw argument
  array and is allowed to fail fast with normal parsing/index errors because the harness is for
  developer use, not polished end-user CLI workflows.
- **Dev harness is a surface over core capabilities, not a second architecture** — the
  existing standalone tools can stay as they are for now, but the target shape is for
  developer workflows such as download, ingest, and query to be surfaced here once their
  logic is folded into `Summerdawn.Evelyn`.
- **Dev harness calls services directly, not the API** — the harness exercises business
  logic through the service layer in-process (fast, no ports required). Validating the API
  surface is done separately with `curl` or by opening the dashboard. There is no good reason
  to add API client calls to the harness: it would require the API to be running, duplicate
  what `curl` already does trivially, and blur the harness's purpose as a direct-service tool.
- **Dev harness stays string-array based** — `Summerdawn.Evelyn.DevHarness` is intentionally
  a minimal internal validation surface, not a polished CLI product. Commands are registered in
  `Program.cs`, implemented in `CommandHandler`, and take raw `--arguments` plus per-command
  `--settings` / `--verbose` options rather than typed command-specific option models.
- **Ingest orchestration belongs in core, not in the dev harness** — the harness should only
  map raw argument positions to a small number of service calls. Run creation/resume logic,
  downloader wrappers, import wrappers, and ingest-specific HTTP client wiring live in
  `Summerdawn.Evelyn.Ingest` and are registered by the core DI extensions so future harness
  edits do not drift back into hand-built CLI logic.



## Enrichment consolidation (2025-05-31)

- **Port the existing Python enrichment behavior before redesigning the model** — this step is
  about removing the `tools\` POC and putting the current deterministic build, interaction
  summarization, and LinkedIn profile enrichment into the real C# project layout. Schema and
  pipeline redesign are intentionally deferred to a later step.
- **No schema changes for the C# enrichment port** — the current clean schema already supports
  the Python POC output shape, so the port writes into the existing `contacts`,
  `contact_identities`, `contact_attributes`, `interactions`, `interaction_contacts`,
  `interaction_attributes`, `source_processing`, and `public_linkedin_profiles` tables as-is.
- **Repository owns enrichment SQL; services orchestrate coarse phases** — raw-to-clean batch
  loading, cross-database `ATTACH DATABASE`, deterministic projection replacement, interaction
  enrichment reads/writes, and LinkedIn profile upserts belong in
  `SqliteEvelynCleanRepository`. `EnrichmentBuildService`, `InteractionEnrichmentService`, and
  `LinkedInProfileEnrichmentService` coordinate those repository calls rather than building
  their own ad-hoc SQL.
- **Prompt/config moved into the core agent surface** — the interaction-summary prompt now lives
  in `Summerdawn.Evelyn\Agents\interaction-enrichment-system-prompt.md` and is wired through the
  embedded `agents.json` entry `interaction-enrichment`, instead of being left as loose markdown
  beside Python scripts.
- **Enrichment validation uses a tiny AppData smoke fixture, not a checked-in test project** —
  to avoid churn from maintaining automated integration fixtures during active schema/pipeline
  work, the validation path is: create a tiny raw SQLite fixture in `%LOCALAPPDATA%`, create a
  fresh clean SQLite database, and run the dev harness commands against those files.

## Ingest consolidation (2025-05-30)

- **Consolidated three standalone CLI tools into `Summerdawn.Evelyn/Ingest/`** — the LinkedIn
  downloader, Microsoft downloader, and importer were early prototypes living as independent
  projects (`tools/Summerdawn.Evelyn.Downloader.LinkedIn`, `tools/Summerdawn.Evelyn.Downloader.Microsoft`,
  `src/Summerdawn.Evelyn.Importer`). They have been merged into the main library under
  `Summerdawn.Evelyn.Ingest` and exposed as four new `evelyn-dev` subcommands:
  `download-linkedin`, `download-microsoft`, `import-linkedin`, `import-microsoft`.
- **`Run` records renamed to `LinkedInRun` / `MicrosoftRun`** — both downloaders had a
  private record named `Run`. Disambiguating them was required once they shared a namespace,
  and named types are clearer in serialized run.json files anyway.
- **Download commands build their own minimal `ServiceProvider`** — the download commands
  need a typed `HttpClient` with retry/auth handlers (Polly via `Microsoft.Extensions.Http.Resilience`)
  but do not need the full Evelyn DI stack. They construct an isolated `ServiceProvider` for
  just their HTTP client and tear it down on completion.
- **Import commands use `SqliteEvelynRawRepository` directly** — imports do not go through the full
  Evelyn agent DI; they open a connection, call `CreateAsync`/`MigrateAsync`, and hand the
  repository to `ImportOrchestrator`. This matches the prototype behavior and avoids needing credentials.
- **Expected export folder structure** — the importer expects exports under
  `{exportRoot}/Microsoft/{userId}/...` and `{exportRoot}/LinkedIn/{userId}/...`. When using
  `download-microsoft` or `download-linkedin`, pass the provider-specific subdirectory as
  `--output` (e.g. `--output "{dir}/Microsoft"`) so the import paths line up correctly.
- **`Summerdawn.Evelyn` now depends on `Summerdawn.Evelyn.Database`** — `ImportOrchestrator`
  uses `IEvelynRawRepository` / `SqliteEvelynRawRepository`. This new edge was necessary and
  is appropriate: ingest is a first-class product capability, not a test or tooling concern.
