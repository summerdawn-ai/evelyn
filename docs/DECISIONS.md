# Architecture Decisions

This is the append-only record of durable repository-specific decisions. Add a new row at the end of the table; do not revise or reorder historical rows. When a decision supersedes an earlier one, state that explicitly in its notes.

| Date | Area | Subarea | Decision and Notes |
| --- | --- | --- | --- |
| 2026-05-22 | Database | Storage | Use SQLite for Evelyn's local data: it is embedded, file-based, cross-platform, actively maintained, and needs no separate service. |
| 2026-05-22 | Database | Schema | Keep SQL as a first-class part of the database boundary. Schemas and migrations are explicit embedded SQL resources, ordered by manifests. |
| 2026-05-22 | Import | Microsoft Graph | Use plain `HttpClient` with a custom authentication handler rather than the Graph SDK, which adds dependencies and hides HTTP behavior needed by the importer. |
| 2026-05-22 | Import | Microsoft Graph | Request immutable Graph IDs so persisted source identifiers remain stable across exports. |
| 2026-05-25 | Agents | Query Tool | Use direct read-only SQLite SQL as the agent-facing query surface instead of adding a separate query abstraction over it. |
| 2026-05-30 | API | Host Shape | Keep the API query-first and use minimal endpoint routing; business logic stays in the core project. |
| 2026-06-03 | Solution | Project Boundaries | Keep shared product logic in `Summerdawn.Evelyn`; split the database, API, dashboard, and dev harness only at their real responsibility boundaries. |
| 2026-06-03 | Pipeline | Storage | Use three local SQLite databases: `raw.db` for sensitive imported source material, `derived.db` for the relationship graph and workflow state, and `shared.db` for reusable cache data. |
| 2026-06-03 | Pipeline | Source Of Truth | Keep imported payloads in `raw.db`; derived rows retain only the source references needed to reload evidence. |
| 2026-06-03 | Pipeline | Stages | Keep conversion deterministic. Use agents only where semantic judgment is needed during refinement and query. |
| 2026-06-03 | Pipeline | Storage | Do not introduce a separate draft database; conversion and refinement write their workflow state directly into `derived.db`. |
| 2026-06-03 | Pipeline | Refinement | Refine interactions before contact enrichment so interaction-derived entities and participations are available to the same refinement run. |
| 2026-06-03 | Pipeline | Public Profiles | Always use the cache-backed LinkedIn profile client; keep reusable public profile payloads in `shared.db`, outside the raw source and relationship graph databases. |
| 2026-06-03 | Agents | Framework | Use Microsoft Agents AI rather than Semantic Kernel. |
| 2026-06-03 | Agents | Definitions | Keep agent definitions and prompts as embedded resources versioned with the core project. Compose tools in code from configured tool keys. |
| 2026-06-03 | Database | Access Model | Keep the raw database behind an explicit repository; use EF Core contexts for the derived graph and shared cache. |
| 2026-06-03 | Dashboard | Client Boundary | Keep the dashboard as a client-side Blazor WebAssembly application that calls the API over HTTP; do not place server-side logic in it. |
| 2026-06-03 | Dev Harness | Responsibility | Keep the dev harness as a thin internal CLI that adapts raw command arguments to typed core services and calls those services directly, not through the API. |
| 2026-06-03 | Dev Harness | Database Commands | Keep database create commands create-only; they fail when the target database already exists rather than performing migrations. |
| 2026-06-04 | Solution | Configuration | Bind configuration at composition roots. `EvelynOptions` is a settings shape, not a dependency injected into domain services. |
| 2026-06-10 | Database | Timestamps | Use centrally maintained UTC `DateTime` audit fields for row lifetime, while SQLite persists their text-compatible representation. |
| 2026-06-12 | Database | Attributes And Notes | Keep normalized attributes and readable prose notes as separate models. Use fixed attribute types with open, kebab-case relations. |
| 2026-06-12 | Database | Provenance | Standardize provenance-bearing derived rows on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`. |
| 2026-06-13 | Database | Raw Collections | Store raw email participants and calendar attendees as JSON on their parent source rows rather than maintaining unused raw child tables. |
| 2026-06-13 | Pipeline | Orchestration | Keep stage orchestration separate from stage work: orchestration entry points schedule capability-owned workers, processors, and helpers. |
| 2026-06-18 | Database | Graph | Anchor participations to `ContactIdentity`, not directly to `Contact`, so identity reassignment preserves interaction provenance and remains reversible. |
| 2026-06-18 | Database | Deduplication | Treat `ContactIdentity.ContactId IS NULL` as the unresolved-identity queue; do not add a separate eligibility flag. |
| 2026-06-18 | Database | Identity Model | Keep interaction participants as their own identity type instead of reusing imported contact identities, preserving historical participant labels when source contacts change. |
| 2026-06-18 | Refinement | Contact Rollup | Schedule contact rollup from timestamps, not a boolean flag: roll up when visible interaction or participation evidence is newer than `LastRollupUtc`. |
| 2026-06-22 | Pipeline | Conversion | Preserve refinement-owned prose and filtering state when conversion refreshes deterministic source-backed fields. |
| 2026-06-22 | Pipeline | Filtering | Keep conversion permissive for calendar events, including zero-participant events; refinement decides privacy and relevance with richer context. |
| 2026-06-22 | Refinement | Contact Attribution | Run LinkedIn-timed first-meeting attribution after contact enrichment and before contact rollup; attribution mutates participation evidence that rollup consumes. |
| 2026-06-23 | Pipeline | Source Tracking | Keep stable source identity (`SourceReference`) separate from source freshness (`SourceVersion`). |
| 2026-06-23 | Pipeline | Refinement | Run refinement through independently scoped per-item workers, while serializing derived-database commits so progress is durable without sharing EF Core state across workers. |
| 2026-06-23 | Pipeline | Conversion | Let each conversion worker own its durable database boundary rather than wrapping all workers in one shared transaction. |
| 2026-07-05 | Agents | Sessions | Use provider-managed conversation continuity when supported; retain chat-completions support for workflows that do not need hosted conversations. |
| 2026-07-21 | Agents | Definitions | Keep `agents.json` and Markdown prompts rather than adopting pre-release declarative-agent YAML. Provider routing still requires custom configuration, and scoped DI-dependent tools must remain wired in code. |
| 2026-08-09 | Pipeline | Agent Providers | Apply optional concurrency limits at the chat-client provider boundary so all agents using a provider share one gate. |
| 2026-08-09 | Agents | Query Tool | Execute agent-authored read-only SQL against the derived database; permit one to five statements per tool call. |
| 2026-08-09 | Dev Harness | Logging | Use Karambolo for optional file logging. Keep it disabled by default and rely on provider behavior rather than adding custom rotation or retention. |
| 2026-08-23 | Agents | Foundry Sessions | Use the Foundry Project conversations endpoint to create reusable `conv_*` conversations. Ordinary Responses calls can continue one but do not create one. |
| 2026-08-24 | API | AG-UI | Create and inject a Foundry `conv_*` conversation when an AG-UI request lacks a usable hosted thread ID. Raw provider-event and tool-activity redaction remains pending upstream AG-UI support. |
| 2026-08-24 | API | A2A | Bridge opaque A2A context IDs to Foundry conversations in the hosted session store. The in-memory mapping is intentionally limited to the API process lifetime. |
| 2026-08-24 | API | A2A | Support both HTTP+JSON and JSON-RPC A2A bindings over the same agent and session behavior. |
| 2026-08-24 | Configuration | Azure Credentials | Keep Azure Identity settings in typed `Credential` subsections for Foundry project providers and the Microsoft connector. Credentials are created solely from their own subsection; the Microsoft connector has no independent tenant setting. |
| 2026-08-24 | Dashboard | Streaming | Switch the frontend from the custom streaming implementation to AG-UI over SSE to reduce client complexity and expose standardized reasoning traces and agent activity in the dashboard. |
| 2026-08-25 | Pipeline | Deduplication | Use configured concurrency for unresolved-identity decisions to avoid serializing thousands of agent calls; accept rare simultaneous promotions. Keep skips unresolved for later evidence. |
| 2026-08-29 | Refinement | Contact Attribution | Do not alter the derived data model or ingestion flow with attribution flags or workflow properties on contacts, identities, or interactions. Keep attribution scheduling based on existing data and refactor filtering only within `RefinementService`; additional durable markers would overengineer this narrow feature. |
| 2026-09-02 | Database | Data Model | Do not add `LastAttributedUtc` or `LastEnrichedUtc`. Under the current orchestration, `LastAttributedUtc` is redundant with `LastRollupUtc`; `LastEnrichedUtc` cannot replace the `NeedsEnrichment` workflow flag because generic row update timestamps also reflect unrelated mutations. |
| 2026-09-06 | API | Federation | Serve external callers with a second, restricted federated query agent on its own `/api/a2a/federation` A2A route group instead of switching tools or prompts inside the internal query agent, so the internal toolset is unreachable from outside. Authenticate federation callers by API key at the HTTP layer, look up the linked policy, and add it to the agent prompt. |
| 2026-09-07 | Agents | Query Tool | Use Microsoft Agent Framework's built-in `AllowMultipleToolCalls` setting to allow multiple database queries per turn instead of building our own batching into the `execute_sql` handler; this keeps tool contracts simple. |
| 2026-09-07 | Agents | Assistant Agent | Evolve the existing query agent into the main assistant; do not create a new assistant with a `query_agent` tool. This avoids slow responses due to repeated agent-to-agent handoffs within one turn. |
| 2026-09-07 | Agents | Database-Writing Tools | Use typed tools, not raw SQL, for all agent-facing database write access. Common workflows should minimize model/tool round-trips: for example, record an interaction with its participants and attributes in one call. |
| 2026-09-07 | Federation | Model | Federation means asking another user's Evelyn under the policy they granted the caller; it does not copy or push shared graph data into the caller's database. Let the user define policies in plain language, and provide the policy to the federation agent (and query validator). |
| 2026-09-07 | Federation | Security | Do not leave authorization of a peer's query to the federation agent. Instead, derive a list of allowed database tables/views/queries from the plain-language policy and use a deterministic query validator to check the query against it. |
| 2026-09-07 | Federation | Multi-User | Keep the same federation model in a future multi-user cloud, just switch the implementation of `ask_another_agent`: Instead of using A2A, requests between co-hosted users can execute in-process against the owner's scoped data, while still being checked against the grant policy. |
| 2026-09-07 | Database | App | Keep app data, including federation policies, outside the derived database. This keeps flexible SQL queries from reading sensitive app data. Grant agent access to policies etc. via strictly typed tools, not `execute_sql`. |
| 2026-09-07 | Database | Multi-User | Plan to use Azure SQL with row-level security for a future multi-user database. The user id can be injected into the database session from the request context, and used to restrict queries to the authenticated user's data. |
| 2026-09-07 | API | Multi-User | Use the same API surface and authentication concepts for a future cloud (multi-user) database as for the current local (single-user) database topology. Map an API key or JWT to request identity and claims, then scope data and conversation access to that user and any granted sharing policy. |
| 2026-09-08 | Agents | Instructions | Make compact, database-backed data, such as the list of external peers and caller grants, directly available to an agent in a fresh system message on every invocation rather than exposing it through a tool. This avoids a model/tool round-trip while allowing data changes and policy revocations to take effect without restarting the API; continued conversations also receive the fresh message because safely suppressing it would retain stale data. |
| 2026-09-08 | Federation | Administration | Keep federation grant and peer administration in the core `FederationService`, so the API, dashboard, dev harness, and agent tools share name validation and peer-policy verification. Agents receive only safe share-grant summaries; peer endpoints and credentials remain confined to administrator APIs and the core service. |
