# Design Notes

Running log of non-obvious design decisions so we remember why things are the way they are.

## Tools: Microsoft Downloader (`download-microsoft`)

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

## Tools: LinkedIn Downloader (`download-linkedin`)

- **Bearer token only** — LinkedIn's Member Data Portability API uses a long-lived access
  token; there is no token-refresh flow implemented. Regenerate the token if it expires.
- **Pagination follows `rel=next` links exclusively** — LinkedIn's `paging.count` and
  `paging.total` fields are unreliable (see
  [tools/Summerdawn.Evelyn.Downloader.LinkedIn/README.md](tools/Summerdawn.Evelyn.Downloader.LinkedIn/README.md)
  for a full explanation of the API's unusual behaviour). The only correct termination
  signal is a 404 response.
- **`start` is a page index, not an item offset** — do not multiply by `count`. The API
  stores data as fixed-size (~802 KB) JSON blobs; page item counts vary accordingly.
- **Domains supported**: `CONNECTIONS` (`--connections`) and `INBOX` (`--messages`).
  Other domains exist in the DMA API but are not needed for this project.
- **`UserId` for folder naming only** — the LinkedIn user ID from settings is used solely
  to construct the output path (`<output>/<userId>/Connections|Inbox/...`). It is never
  sent in an API request.

## Database: SQLite ingest store

- **SQLite over SQL Server Compact / LocalDB** — SQLite is embedded, file-based, actively
  maintained, cross-platform, and requires no service installation. SQL Server Compact is
  effectively dead, and LocalDB still pulls in SQL Server-specific tooling/runtime
  assumptions that are unnecessary for a local prototype.
- **Database path in LocalAppData** — the ingest database lives at
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.db` so it behaves like per-user application
  state rather than repo data.
- **SQL treated as a first-class language** — each table or FTS object lives in its own
  `.sql` file under `src/Summerdawn.Evelyn.Database\sql`, and `schema.json` defines the
  exact execution order for database creation.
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

## Agent Chat Dashboard (MVP)

### Architecture decisions

- **Blazor Server (not WASM + separate Web API)** — Blazor Server renders on the server and
  uses SignalR for DOM updates, eliminating the need for a separate HTTP API layer between
  the frontend and the agent service. The entire server-side stack is one process, which is
  simpler to deploy and debug during the MVP phase. WASM is better suited once you need
  offline capability or true CDN-hosted frontend deployment.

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

- **Tool registration via `AIFunctionFactory.Create`** — the `execute_sql` tool is a plain
  async `Task<string>` local function that closes over the injected `IEvelynQueryRepository`.
  `AIFunctionFactory.Create` wraps it into an `AIFunction : AITool` that MAF passes to the LLM
  as a JSON schema-described function.

- **`IEvelynQueryRepository` abstraction** — the repository interface exposes only
  `ExecuteQueryAsync(sql)`. This decouples `AgentService` from SQLite specifically and makes
  the dependency easy to mock in tests. SQLite syntax may still appear in the LLM-generated
  queries, but the C# code itself is storage-agnostic.

- **`Summerdawn.Evelyn.Services` as shared library** — `AgentService` and the repository live
  in a separate class library so they can be referenced by both the Dashboard and any future
  CLI or background service (e.g., the DevHarness already uses it today).

- **DI extension method `AddEvelynServices(IConfiguration)`** — follows the MCPifier
  pattern: a single call in `Program.cs` registers everything. Internally it binds
  `Evelyn:Agent:*` config and adds a `PostConfigure` fallback that reads `OpenRouter:ApiKey`
  so the existing local `appsettings.json` (which uses that key name) works without changes.

- **Schema as embedded Markdown resource** — the enriched DB schema and query tips are
  embedded in `Prompts/agent-system-prompt.md` and loaded at startup. This keeps the
  schema description version-controlled alongside the code and avoids a runtime database
  introspection call on every request.

- **`AgentService` is Scoped, repository is Singleton** — in Blazor Server each browser
  circuit (tab) gets its own scoped `AgentService`, giving each tab an isolated `AgentSession`
  with its own conversation history. The repository has no per-request state and is safe as
  a singleton.

- **`@bind:event="oninput"` for the chat textarea** — the default `@bind` uses `onchange`,
  which only fires on blur, leaving `inputText` empty until the user clicks away. Using
  `oninput` keeps the bound field in sync as the user types, so the Send button enable/disable
  state and Ctrl+Enter submission work correctly.

- **Local `appsettings.json` loaded automatically** — the Dashboard's `Program.cs` prepends
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` to the configuration chain, so the
  same local credentials file used by the DevHarness and other tools is picked up without
  any extra environment variables or CLI flags.


