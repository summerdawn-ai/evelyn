# Design Notes

Running log of durable design decisions so we remember why things are the way they are.

This file is append-only. Existing entries are historical records and later changes in direction should be added as new bullets at the end of the relevant section rather than rewriting earlier decisions.

## Solution

- **Split by real responsibility boundaries** — keep shared product logic centralized and split projects only where the boundary is real.
  - **`Summerdawn.Evelyn`** — main product library for ingest, convert, enrich, query, agents, clients, and configuration.
  - **`Summerdawn.Evelyn.Database`** — separate data boundary that owns SQL files, records, and repository implementations.
  - **`Summerdawn.Evelyn.Api`** — thin query-facing HTTP adapter.
  - **`Summerdawn.Evelyn.Dashboard`** — separate UI project because Blazor/WebAssembly concerns are a real boundary.
  - **`Summerdawn.Evelyn.DevHarness`** — thin developer-facing wrapper over the real libraries for ad-hoc validation.
- **Dev harness parses, core stays typed** — `Summerdawn.Evelyn.DevHarness` owns raw string coercion from `--arguments`, while `Summerdawn.Evelyn` services expose normal typed APIs.
- **Configuration is composition-root only** — `EvelynOptions` is just the bound settings shape; services do not inject it, and host startup owns path resolution plus HTTP client wiring.
- **Default local paths live on `EvelynOptions`** — there is no separate `EvelynPaths` helper; code that truly needs the built-in default uses `EvelynOptions.DefaultDataDirectory`.
- **No checked-in solution file** — `Evelyn.slnx` was removed because keeping the project list and virtual folders in sync with the repo was needless maintenance. Building `src\` and testing the relevant projects directly is enough.
- **App surfaces now split into shared app-core plus native/web shells** — `Summerdawn.Evelyn.App` owns endpoint/auth state, chat session persistence, and app-facing query client logic; `Summerdawn.Evelyn.App.Maui` is the Android-first native shell for that shared core, while the existing Dashboard remains a separate reference implementation until a later `App.Web` migration happens.
- **The mobile app keeps connection setup off the main chat surface** — the MAUI shell uses a dedicated connection screen for endpoint/API-key management, while the main screen stays focused on status, prompts, transcript, and compose/send flow.

## Core

### Microsoft Downloader

- **No Graph SDK** — use plain `HttpClient` with a custom authentication handler. The Graph SDK would add a large dependency tree and hide the HTTP details we care about.
- **`$top=200`, not `odata.maxpagesize`** — standard Graph endpoints ignore `Prefer: odata.maxpagesize`; use `$top` instead.
- **Immutable IDs** — every request includes `Prefer: IdType="ImmutableId"` so item IDs stay stable across exports and are safe as database keys.
- **Page files, not item files** — each API response page is saved as one compact JSON file. Per-item splitting is a separate processing concern.
- **Resumable runs** — `run.json` records `nextLink` and the last completed page number so downloads can continue later.
- **Microsoft contacts include `personalNotes` by default** — handwritten notes need to survive into raw export and SQLite ingest.
- **Calendar uses `calendarView` for bounded history windows** — it expands recurring series within the requested window, which fits interaction-history backfills better than `/events`.
- **Calendar windows are caller-controlled** — `calendarView` requires `--start` and `--end`, Graph rejects spans above 1825 days, and chunking remains the caller's responsibility for now.
- **Raw Microsoft email rows do not reliably reveal sent-vs-received direction** — current findings from the imported mailbox are that neither the stored Graph mail fields nor `SentAtUtc` versus `ReceivedAtUtc` ordering cleanly determines whether one message was sent or received, because the mailbox contains self-addressed and cross-alias mail and some older rows have anomalous timestamp data.

### LinkedIn Downloader

- **Bearer token only** — LinkedIn's portability API uses a long-lived access token; there is no refresh flow implemented.
- **Pagination follows `rel=next` links only** — LinkedIn's `paging.count` and `paging.total` fields are unreliable.
- **`start` is a page index, not an item offset** — do not multiply by `count`.
- **Domains supported** — `Connections` and `Inbox` are the only current portability domains needed by Evelyn.
- **`UserId` is for folder naming only** — it is not sent in API requests.

### Pipeline and Enrichment

- **The active pipeline is `raw.db` -> `derived.db` + `shared.db`** — the legacy clean database has been removed from the working architecture.
- **No separate draft database** — convert and enrich write directly into the main derived tables and track workflow state in place.
- **Convert is deterministic** — source contacts, synthetic seed interactions, email conversations, LinkedIn conversations, calendar events, and participations are built without LLM calls.
- **Enrich runs in place on the derived graph** — `EnrichService` loads collated interactions, reloads detailed source material from the raw snapshot, filters/enriches interactions, then enriches contacts.
- **Interaction enrichment runs before contact enrichment** — new contact-shaped entities and participations discovered during interaction enrichment should be available to the same refinement run.
- **Current enrichment is serial, future enrichment should be parallel per interaction** — each interaction is intentionally shaped as an independent work item so the stage can be parallelized later without redesigning the data model.
- **Derived rows keep only opaque source references to raw data** — the derived database must stay free of raw/private payloads. `SourceReference` is the bridge back to raw context when a later stage needs to reload the source material.
- **Private and irrelevant interactions remain stored locally but explicitly flagged** — filtering does not delete source history; it changes workflow/query visibility.
- **Public LinkedIn profile enrichment is always cache-backed and only live when configured** — the default DI graph always resolves `CachingLinkedInProfileClient`, and only registers the live Apify HTTP client when `Evelyn:Connectors:LinkedInProfile:Provider` is `Apify` and `Evelyn:Connectors:LinkedInProfile:Apify:BaseUrl` is configured.
- **Shared cache is a separate concern from the main relationship graph** — public-profile payloads belong in `shared.db`, not in `raw.db` and not in the main derived graph tables.
- **Enrichment prompts and config are embedded resources** — prompt markdown and `agents.json` live in the core project so agent behavior stays versioned with the code.
- **UTC timestamps, not date-only values** — interaction history stores UTC instants and leaves timezone-sensitive display decisions to later layers.
- **Contact processing state now drives the remaining refinement queue** — contact enrichment only loads `Candidate` contacts, and contacts move to `Enriched` once refinement has fully reviewed them.
- **Enrichment now overlaps agent calls but keeps one derived-db writer** — `EnrichService` runs interaction/contact agent work with bounded concurrency, then serializes derived-db commits so partial progress is durable without sharing EF Core state across workers.
- **The LinkedIn profile cache client owns its own EF-safety gate** — callers should be able to treat `ILinkedInProfileClient` as thread-safe, so `CachingLinkedInProfileClient` serializes access to its scoped shared-db context internally instead of pushing that concern into enrichment services.
- **Refinement now runs through per-item workers** — the active enrichment path queries only enrichable interaction/contact IDs, creates a DI scope per work item, reloads targeted raw rows on demand, and leaves snapshot-style raw loading as a legacy helper rather than the refinement execution model.
- **Refinement queue counts exclude non-enrichable synthetic contact-created interactions** — `OutlookContactCreated` and `LinkedInConnectionCreated` rows can remain collated without inflating the actionable interaction queue.
- **`EnrichService` is once again the canonical refinement orchestrator name** — the temporary `ParallelEnrichService` split was removed after validation, and the worker-based parallel implementation now lives directly under the historical `EnrichService` type name.
- **Raw database selection is composition-root only** — import, convert, and enrich now always use the DI-configured raw repository resolved from `Evelyn:DataDirectory`; switching database sets happens by changing configuration, not by passing raw database paths into service methods.
- **Live LinkedIn profile lookups are gated only by Apify credentials** — `CachingLinkedInProfileClient` is always the outer client, and the live Apify HTTP client is only registered when `Evelyn:Connectors:Apify:ApiKey` is configured; there is no separate provider selector in the current config shape.
- **The active pipeline vocabulary is Import, Conversion, Refinement, and Query** — those remain the four stage names even when individual stage internals later split into more specialized activities or workers.
- **Stage orchestration and stage work are separate responsibilities** — stage entry-point services live under `Summerdawn.Evelyn.Orchestration`, while deterministic/agentic workers, builders, and helpers stay in the capability namespaces that own the actual work.
- **Stage-two conversion now separates orchestration from per-source workers** — `ConversionService` owns ordering, reset behavior, and run-level statistics, while source-specific conversion workers load their own raw rows and persist one coherent deterministic batch each. We are landing those seams before incremental upsert behavior so the first refactor preserves today's rebuild semantics.
- **`SourceReference` stays stable identity-only and freshness lives separately** — incremental conversion will add a separate source-version field (for example an Outlook ETag) rather than overloading `SourceReference`, because `SourceReference` already acts as the stable lookup key back to raw context and, for interactions, participates in derived uniqueness.
- **Not every source participates in versioned incremental upsert** — LinkedIn connections are treated as append-only for now, so reruns only insert newly seen connections, while conversation windows are treated as immutable enough that we do not version them and instead only adjust their time bounds when new source windows arrive.
- **Incremental conversation updates optimize for valid non-overlapping windows, not perfect historical consolidation** — when a new email or LinkedIn conversation window is converted later, it may extend one existing window forward or backward if they overlap or sit within the inactivity gap; otherwise it becomes a new window, and if a later existing window already starts inside the candidate range, the new window should stop before that later window rather than merging multiple historical windows into one.
- **Conversion reruns should preserve refinement-owned text even when deterministic source shape changes** — a conversion update may replace conversion-owned participations, imported notes, deterministic attributes, titles, descriptions, and time bounds, but it should re-mark the entity for refinement instead of clearing agent-authored summaries or rollups because later reruns may only have partial raw context.
- **Refinement is not one indivisible action** — user-facing entry points can trigger interaction and contact refinement independently, even though both belong to the same refinement area.
- **Contact deduplication now combines deterministic guardrails with an agent decision** — contacts with any unenriched or draft interactions stay queued so the agent sees the full interaction picture, contacts with no visible interactions are deleted outright, and surviving candidates are sent to a deduplication agent that decides merge, promote, or delete before rollup.
- **Contact deduplication candidate discovery now stays agent-driven** — the deduplication agent can query a constrained derived-db schema through `execute_sql` instead of receiving a deterministic bounded match set from worker heuristics.
- **Dedup guardrails currently prioritize observability over hard budgets** — `execute_sql` calls are debug-logged per statement, while SQL-call and time budgets remain a future option if live runs show they are needed.
- **Contact deduplication now rechecks risky promote decisions before finalizing them** — when the agent promotes a full-name candidate, the worker still merges instead if there is exactly one likely existing match in noisy/reordered name text or in renamed-person email evidence.
- **Combined multi-person contact labels can now collapse to one primary person** — when a candidate like `Patrick & Claudia Harnischmacher` has email evidence that clearly supports one named person, the worker promotes that canonical single-person contact and drops conflicting email identities from the other person.
- **Conversion, deduplication, and enrichment workers may run concurrently and the `ContactManager` cache must be safe across them** — a fully cacheless `ContactManager` was prototyped but abandoned because direct EF Core lookups per call caused the conversion stage to regress from ~22 s to several minutes on a real-sized dataset (see tag `abandoned/cacheless-contact-manager`, commit `77fe26b`). The planned approach is a self-healing cache: the `ContactManager` retains its in-memory identity/name index but polls `LastUpdatedUtc` watermarks on each lookup and merges any new or modified contacts and identities into the live cache as deltas, avoiding a full rebuild.
- **Contact deduplication now lets the agent decide even when visible interaction evidence is empty** — the worker still skips identities whose interactions have not been enriched yet, but it no longer hard-deletes “no visible interactions” cases before the agent sees them.
- **Contact enrichment now owns desired-state sync for objective contact details, attributes, and notes** — the agent returns the full desired `ContactEnrichment` state for canonical contact fields, summary, attributes, and notes, while code diffs only `SourceKind = ContactEnrichment` rows so reruns preserve unchanged row identities and timestamps. Contact enrichment still never creates or modifies identities.
- **Contact enrichment prompts now only surface source-backed contact identities** — the builder filters out interaction-participant, interaction-mention, and email identities, and the prompt text now makes the derived-contact plus cached-profile fallback explicit so missing raw rows do not lower fidelity.
- **`ObservedUtc` has been removed from note and attribute rows for now** — we could not define a crisp, consistently useful meaning for it across Outlook notes, public-profile facts, and interaction-derived statements, and the field kept collapsing into a fuzzy mix of provenance time, fact-validity time, and event time. Enrichment/output contracts and the derived schema now omit it until there is a clear timestamp model with a real use case and separate fields for separate meanings.
- **Refinement naming now splits workers from processors** — stage-three work uses `*Worker` for eligibility and persistence, `*Processor` for prompt/parse logic, and feature-local `Models` folders for shared payloads and results so the refinement namespace no longer mixes older refinement vocabulary.
- **Stage-two incremental conversion now persists stable source references plus optional source versions on source-backed rows** — Outlook contacts now track their raw `ContactId` plus Microsoft `ChangeKey` on both the contact and its source-owned identities, calendar events track their raw `EventId` plus Microsoft `ChangeKey`, LinkedIn connections track a stable profile reference without a freshness token, and conversation windows stay versionless so reruns can extend bounds without pretending they have a complete source snapshot. If an Outlook import omits `ChangeKey`, conversion still refreshes the row and clears any previously stored version token rather than preserving stale freshness data.
- **Conversion workers now own the durable database boundary** — `ConversionService` no longer wraps all stage-two workers in one shared transaction, because each worker must be runnable on its own from the dev harness and persist its own completed batch independently of the other workers.
- **Outlook contact conversion now absorbs earlier interaction-participant ownership for newly introduced email addresses** — when a converted Outlook contact adds an email that already belongs to an `InteractionParticipant` identity, the worker reassigns that identity to the Outlook contact inside the same conversion save; if the identity had already been promoted into a non-Outlook contact, the worker moves that contact's identities onto the Outlook contact, discards its notes and attributes, and deletes the losing contact instead of leaving duplicate contacts for the same email.
- **Deterministic interaction conversion now skips irrelevant rows instead of storing them in the derived database** — email and LinkedIn processors inspect a provider-neutral converted interaction candidate before touching `ContactManager`; self-only email, automated/transactional system mail, very large broadcast email, anonymous `LinkedIn Member` threads, and sponsored LinkedIn inbox threads are dropped from the derived database and only logged as filtered during conversion so reruns stay idempotent without creating dangling identities or wasting refinement work. Ordinary email group threads are still kept, but deterministic participant resolution is capped at five meaningful external people.

## Agents

- **Contact enrichment and rollup both provide the current contact state back to the agent** — sending the existing summary/history and agent-owned rows helps reruns stay consistent and reduces avoidable churn when the evidence has not materially changed.
- **Contact rollup lets the agent judge relationship strength** — the model can weigh richer evidence than a fixed formula, including interaction history, durable notes, and softer relationship signals; a future decay pass can lower stale strength over time when fresh interactions stop.
- **Contact rollup asks the agent for current-state-aware patches, not full desired state** — the worker runs whenever new interaction evidence arrives, so minimal `null`/empty output reduces drift risk, helps the existing history stay stable across reruns, and keeps output-token cost low when nothing meaningful changed.
- **Interaction-derived contact notes are add-only for now** — rollup can promote durable notes upward from interactions, but it does not yet try to retract or rewrite older `ContactRollup` notes until there is a clearer note lifecycle model.
- **Rollup uses aggregates and per-interaction history for different jobs** — grouped interaction attributes are better evidence for durable contact-level inferences like recurring interests, while per-interaction snippets are what make relationship history text believable and specific.
- **LinkedIn-timed attribution should run before contact rollup** — the rollup batch is intentionally ordered as attribution prepass, then rollup, so any inferred first-meeting event becomes part of the visible interaction evidence before relationship history and strength are recomputed.
- **Contact attribution and rollup should both run after contact enrichment** — enriched profile context (including cached public LinkedIn profiles and canonical contact details) gives attribution a better shot at judging nearby candidate events, and gives rollup better context for interpreting the resulting interaction history.
- **Attribution and rollup share one orchestration pass but stay separate workers** — attribution exists only to improve rollup input, so batch scheduling keeps them adjacent, but attribution still owns graph mutation (`Participation`) while rollup owns contact-level history and relationship state.

### AI Agent Layer Design

- **Microsoft Agent Framework, not Semantic Kernel** — `Microsoft.Agents.AI` / `Microsoft.Agents.AI.OpenAI` is the current agent abstraction.
- **`AsIChatClient()` is the critical bridge** — `AsAIAgent()` expects `IChatClient`, not OpenAI's concrete chat client.
- **`AIAgentFactory` is singleton, domain services are scoped** — the factory owns static agent definitions and OpenAI client construction; scoped services own sessions and request-shaped behavior.
- **Agent definitions live in embedded `agents.json`** — system prompts can be inline or in separate embedded markdown files.
- **Tools are implemented in code and composed by config** — agent definitions declare tool keys, while `AIAgentFactory` maps those keys to C# tool factories.
- **The query tool executes against the derived repository** — `execute_sql` runs SELECT/CTE queries on `IEvelynDerivedRepository`.
- **Pass scoped `IServiceProvider` into `CreateAsync`** — the singleton factory must not hold scoped dependencies; each tool resolves what it needs from the caller's scope.
- **Model selection is per agent** — each agent definition carries its own model, rather than relying on one global model setting.
- **The query tool now executes against the derived DbContext** — `execute_sql` runs SELECT/CTE queries through `EvelynDerivedDbContext` and its shared read-only SQL helper.
- **Microsoft Agent Framework, not Semantic Kernel** — the current agent stack is built on Microsoft's agent abstractions rather than Semantic Kernel.
- **Query needs provider-managed conversation continuity** — we are replacing the earlier broken session handling with provider-managed server-side sessions so the provider can continue the conversation without the caller tracking chat state.
- **Chat endpoints remain available for non-query use cases** — keeping chat-completions providers supported preserves flexibility for agents and workflows that do not need server-managed conversation IDs.

## Database

### Storage Model

- **Three local SQLite files** — `raw.db` holds imported source material, `derived.db` holds the active relationship graph plus workflow state, and `shared.db` holds reusable cache data.
- **The raw database remains the source of truth for sensitive imported payloads** — later stages rebuild from raw data rather than treating derived rows as the authoritative source text.
- **The derived database is both workflow state and query graph** — provisional rows and queryable rows live in the same tables today and are distinguished by workflow state and flags.
- **A future cleanup/finalization stage is still expected** — it should reconcile provisional contacts, redirect/remove temporary scaffolding rows, and tighten the boundary between in-progress and query-ready data.

### Schema and Naming

- **Derived database naming** — use singular PascalCase table names, PascalCase columns, one file per C# type, string IDs, and string-valued enums.
- **Primary/foreign key naming** — primary keys are `Id`; foreign keys are `<TargetType>Id`.
- **Raw source IDs are case-sensitive** — source IDs from Microsoft exports can differ only by casing, so caches and dictionaries keyed by them must use ordinal comparison.
- **Contact rollups are derived data** — fields such as relationship strength, category, and summary should be recalculated when the linked interaction history changes.
- **Avoid one overloaded state field for everything** — use `ProcessingState` for workflow progression and independent flags for independent concerns such as confidentiality or irrelevance.
- **Application-owned IDs use canonical dashed GUID strings** — SQLite stores those IDs in normal `TEXT` columns, but derived/shared primary and foreign keys should serialize as dashed GUID text rather than source-shaped or dashless identifiers.
- **There is no contact-scoped primary identity flag** — if the product needs a preference order for display or enrichment, that should come from a global ordering of `ContactIdentityType` values instead of a per-contact `IsPrimary` column. The enum order is the canonical preference order for now.
- **Source creation timestamps now live on ContactIdentity as SourceCreatedUtc** — for identity types where it is semantically real (Outlook contacts, LinkedIn connections), `SourceCreatedUtc` records when that identity was created in the source system. Derived contact date attributes (`outlook-contact-created-on`, `linkedin-connected-on`) have been removed because they duplicated identity-scoped source facts; source timestamps are now queryable directly from the identity rows.
- **Interaction participants are their own identity type** — imported contact identities and interaction-era participant appearances are different facts and must not share one row. `InteractionParticipant` keeps the participant email as the identity value and the source-era label in `DisplayName`, so historical names survive later source-contact edits and the same email can legitimately keep multiple participant-era names as sibling identities. The current canonical identity-type order is `OutlookContactId`, `LinkedInProfileUrl`, `EmailAddress`, `InteractionParticipant`, then `InteractionMention`.
- **Contact rollup scheduling is timestamp-based, not flag-based** — `LastRollupUtc` avoids missed updates and race-prone flag toggles because rollup eligibility becomes “there exists newer visible interaction evidence than the last completed rollup snapshot.”

### Implementation Choices

- **Plain records and repository code over EF Core for now** — the refactor intentionally stayed with records plus repository methods so the data model could change without also taking on an ORM migration.
- **SQL stays first-class** — schema and migration SQL files remain explicit embedded resources under the database project.
- **Schema-driven initialization** — `schema.json` and `migrations.json` define creation/migration order.
- **Contacts import is replace-on-rerun** — replaying Microsoft contact exports clears the raw contacts table first so deleted contacts disappear from the raw database.
- **Helper participant tables beat array blobs** — email recipients and calendar attendees are normalized into dedicated tables for predictable indexed queries.
- **FTS only where it helps** — search indexes are used selectively rather than indexing every large text payload.
- **The raw snapshot loader now lives in the raw repository** — once the clean repository was removed, conversion and refinement no longer needed a bridge repository or `ATTACH DATABASE` to read raw enrichment context.
- **EF Core owns the derived and shared relational model** — derived/shared access now goes through `EvelynDerivedDbContext` and `EvelynSharedDbContext`; only the raw database keeps its explicit repository boundary.
- **Entity types replace the old derived/shared record wrappers** — graph-shaped reads now use EF navigation properties on `*Entity` types instead of bespoke `...WithIdentities`, `...WithParticipations`, or repository-specific snapshot wrappers.
- **EF Core contexts share the manifest SQL pipeline through a common base** — `EvelynDbContextBase` exposes `CreateAsync`, `MigrateAsync`, and read-only SQL execution without hiding `DbContext.Database`, while a shared manifest runner keeps repository and context schema behavior aligned.
- **EF Core entity audit timestamps describe database row lifetime, not source-system timestamps** — entity properties and SQLite columns are named `CreatedUtc` / `LastUpdatedUtc` and should be stamped from current UTC time when Evelyn creates or mutates rows.
- **EF Core now stamps row-lifetime timestamps centrally** — derived entities opt into `CreatedUtc` / `LastUpdatedUtc` handling through marker interfaces, and `EvelynDbContextBase.SaveChanges` applies the timestamps so callers no longer assign them manually.
- **Entity audit timestamps are UTC `DateTime` values in code** — SQLite still stores the underlying values through its text-compatible date/time mapping, but EF normalizes reads and writes to UTC `DateTime` so ordering and comparisons stay in the CLR type system.
- **Agent-authored SQLite queries must account for case-sensitive text comparisons** — we are staying with SQLite's default text-comparison behavior for now rather than introducing custom collations, so query-oriented agents should be told explicitly that case sensitivity can affect name and identity matches.
- **Newly written email identities are normalized to lowercase** — email matching is logically case-insensitive, so converted and newly created contact email values should be stored lowercased rather than relying on later query normalization alone.
- **`ContactManager` no longer owns a cross-run contact cache or comparer-based resolver** — interaction participant and mention identity creation now uses direct database lookups keyed by the raw identity fact, and the old provisional-contact resolver path has been removed.
- **The data model is moving toward timestamps everywhere** — shared cache rows now also carry `CreatedUtc` / `LastUpdatedUtc` because the DbContext maintains them automatically and they help with freshness and invalidation checks.
- **Keep `NeedsEnrichment` for now** — timestamps are a useful direction, but the flag remains simpler today because interaction freshness is not yet a clean timestamp-driven rule everywhere.
- **SQLite native package pins should stay on the patched 2.1.11 line** — `SQLitePCLRaw.lib.e_sqlite3` is referenced directly in the SQLite-using projects so restore resolves the non-vulnerable native runtime instead of inheriting 2.1.10 transitively from older package graphs.
- **Raw Outlook rows persist Microsoft Graph `ChangeKey` values** — `Contact`, `EmailMessage`, and `CalendarEvent` store the source `changeKey` in `raw.db` so future Outlook write-back or optimistic-concurrency flows can target the exact version that was imported.
- **Import commands are resource-scoped** — `import-microsoft` and `import-linkedin` now require the same first-argument resource selection as the download commands, the orchestrator only touches the selected resource folder so a rerun cannot accidentally mix old exports from sibling resources, and the default import target is the latest run folder unless a run name is supplied explicitly.
- **Download exports keep the source system in the path** — Microsoft and LinkedIn runs now write under `Export\Microsoft\...` and `Export\LinkedIn\...`, which matches the import traversal and keeps AppData exports easy to inspect by source system.
- **Raw FTS tables were removed** — `raw.db` is not used as a search surface, so the raw full-text indexes were unnecessary complexity and were dropped instead of being kept in sync with import data.
- **The raw database boundary uses typed dates and times too** — raw record models now expose `DateTime` / `DateTime?` (or `DateOnly` where the source value is date-only), and the raw repository parses SQLite text directly so caller code does not need to re-parse timestamps after loading rows.
- **Direct import now has a DB-backed run model separate from legacy file imports** — new direct Microsoft/LinkedIn workers write pages straight into raw tables via upsert and persist resumable run payload/error state in raw `Run`, while the legacy `run.json` + filesystem import path remains intact for compatibility.

### External Boundaries and Enrichment Writes

- **External clients should expose normalized typed results** — provider-specific JSON belongs behind the client boundary; callers should not need to understand raw provider payload shapes.
- **Refinement attribute replacement is currently whole-result scoped** — when interaction enrichment is rerun, the current topic / marker attributes for that interaction are deleted and reinserted as a unit so the summary/topic projection stays internally consistent.
- **If multiple attribute sources start contributing to the same rows, add an explicit change-log model** — do not let one source silently overwrite another forever.
- **Attributes remain the umbrella term even though the rows are statement-like** — the stored row is effectively a structured fact such as “likes eels” or “grew up in Australia,” but `Attribute` still fits the role of normalized owner-bound metadata better than renaming the model to facts or statements.
- **Contact and interaction attributes share one logical schema but keep separate physical tables** — `ContactAttribute` and `InteractionAttribute` should use the same columns and conventions while keeping explicit ownership boundaries that fit EF Core naturally.
- **Standardize primary row classifiers on `Type`, and provenance on `SourceKind` / `SourceMethod` / `SourceReference` where applicable** — first-class content rows should use `Type` for their main category rather than mixing `Type` and `Kind`, while provenance fields should consistently answer where a row came from, how it was produced, and, when needed, which source record it points back to.
- **Attribute rows should stay small and semantic** — use `Type`, `Value`, `Relation`, `Confidence`, `ObservedUtc`, `Stability`, `Evidence`, and row-lifetime timestamps; do not add a qualifier column, and keep disambiguation in `Value` when it is actually needed.
- **Attribute types are a fixed app-defined set, while relations stay open** — `Type` should be a small closed string-valued enum shared across contacts and interactions, while `Relation` should stay normalized but open-ended and stored in kebab-case rather than as a strict enum.
- **The initial attribute type set is intentionally compact** — the current state uses `Topic`, `Location`, `Person`, `Organization`, `Occupation`, and `Date`; person-to-person and user-to-contact relationships live under `Person`, and role facts use `Occupation` rather than a separate `RoleTitle` type.
- **Attribute rows should not carry explicit source-reference columns** — once contact enrichment becomes a fuzzy recalculation over source material plus repeated interaction evidence, per-row source fields create false precision; if human-readable justification is needed, put it in `Evidence` instead.
- **Attribute stability is a first-class concept** — the field name is `Stability`, and the current value set is `Transient`, `Durable`, and `Permanent`.
- **Notes are a separate prose model, not overloaded attributes** — contacts and interactions should each keep dedicated note tables so user and imported prose remain readable, searchable, and preserved across enrichment reruns.
- **Imported source dates belong on the contact as attributes, not as pseudo interactions** — Outlook contact creation and LinkedIn connection dates are real contact facts and should replace the current `OutlookContactCreated` and `LinkedInConnectionCreated` scaffolding interactions.
- **Derived provenance now uses one standardized source bundle across the graph** — provenance-bearing derived rows should consistently use `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`, while `Interaction` keeps `SourceReference` as a separate payload and no longer prefixes it with the source kind.
- **Raw email and calendar participant collections now live on the parent rows as JSON** — the earlier normalized helper tables were based on an expected query surface that we do not actually use, so `EmailMessage.ParticipantsJson` and `CalendarEvent.AttendeesJson` now keep those source-owned child collections embedded with the parent record instead.
- **Interaction participation is anchored to identities, not aggregate contacts** — `Participation` now links to `ContactIdentity` so interaction provenance stays attached to the specific identity that appeared in the source data. This keeps contact deduplication reversible: reassigning an identity to a different contact automatically carries its participations with it, while unresolved identities can stay out of the query-facing graph until they are assigned.
- **Identity deduplication eligibility is `ContactId IS NULL`, not a separate flag** — unresolved `ContactIdentity` rows now queue directly for deduplication, and the dedup worker resolves them by attaching them to an existing contact, promoting them into a new contact, or deleting them. Changing identity ownership must mark the affected contact for enrichment and rollup because interaction evidence now flows through identities.
- **SQLite timestamp columns stay text, database code uses `DateTime`** — the SQLite tables still persist timestamps as strings, but the database project reads them back as `DateTime` and normalizes them to UTC at the EF boundary.
- **Standardize on `DateTime` for UTC timestamps, not `DateTimeOffset`** — code that works only with UTC instants should keep using `DateTime` plus the UTC parsing helpers instead of carrying offset-aware types through the pipeline.

## API

- **Minimal routing, not controllers** — the API is a thin adapter over services; controllers add ceremony the current surface does not need.
- **API surface is query-first** — the current runnable HTTP surface exists to expose query behavior rather than to mirror every internal pipeline command.

## Dashboard

- **Dashboard is Blazor WebAssembly calling the API over HTTP** — this keeps the UI aligned with a standalone remote deployment shape and future mobile/API clients.
- **`@bind:event="oninput"` for chat input** — binding on input keeps the send state and keyboard submission logic in sync as the user types.
- **Local `appsettings.json` is loaded automatically** — the same `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\appsettings.json` convention works across the runnable projects.

## Dev Harness

- **The dev harness is intentionally a thin internal surface** — commands stay string-array based, live in `Program.cs` / `CommandHandler`, and adapt directly to core services.
- **Command help should include the argument shape in the description** — the harness keeps using the built-in `System.CommandLine` help surface, so each command description now carries a short `Args:` signature instead of introducing a custom help formatter.
- **Resource arguments should spell out the accepted values inline** — for download/import/resume commands, the help text and README now show `connections | inbox` or `contacts | email | calendar` directly instead of a generic resource placeholder.
- **Microsoft incremental downloads reuse the previous completed run as a baseline** — the new `download-microsoft-incremental` command clones the last completed Microsoft run, carries forward its output root/select/page size, appends a `lastModifiedDateTime` cutoff for contacts and mail, and uses a 30-day overlap window for calendar because `calendarView` does not support filtering; resume and incremental lookups accept an optional output root and use a run name, not a full path, when a specific prior run is requested.
- **`run-agent` is a thin agent test hook** — the harness resolves a configured agent by key, creates a fresh session, and prints the model response text without adding a new agent abstraction in the harness.
- **Create commands are create-only, not migrate commands** — `create-db-raw`, `create-db-derived`, and `create-db-shared` fail if the target file already exists.
- **The harness calls services directly, not the API** — it validates core behavior in-process without needing an HTTP host.
- **Ingest orchestration belongs in core, not in the dev harness** — downloader/importer wrappers, resume logic, and client wiring live in `Summerdawn.Evelyn.Ingest` and related core services.
- **Pipeline namespaces now separate capability from orchestration** — import-side types live under `Summerdawn.Evelyn.Import`, convert-side helpers under `Summerdawn.Evelyn.Conversion`, refine-side workers/builders under `Summerdawn.Evelyn.Refinement`, and stage entry-point services under `Summerdawn.Evelyn.Orchestration`.
- **The dev harness should expose concrete pipeline activities, not historical umbrella verbs** — refinement commands are `enrich-interactions` and `enrich-contacts` rather than one catch-all `enrich` command, because refinement work is intentionally triggerable in smaller units.
- **The dev harness should expose both queue-wide and single-item refinement hooks** — refinement validation often needs one-item reruns for a chosen interaction, contact, or unresolved identity, so the harness keeps singular commands alongside the batch commands instead of forcing ad-hoc SQL state edits.
- **Contact rollup now writes patch-style interaction-derived state** — rollup updates `Contact.History`, `Contact.Relationship`, and `Contact.RelationshipStrength`, and appends deduped `ContactRollup`-owned contact attributes/notes instead of asking the model to regenerate full desired state each run.
- **Rollup evidence combines aggregates with full interaction history snippets** — prompts include grouped interaction attributes with counts plus per-interaction date/title/summary and interaction notes so the model can produce stable relationship history while still capturing durable topic signals.
- **Refinement orchestration now includes explicit contact-rollup commands** — `rollup-contacts` schedules timestamp-eligible contacts (`LastUpdatedUtc > LastRollupUtc` on visible interactions), while `rollup-contact` force-runs a single contact for targeted validation.
- **LinkedIn-timed first-meeting attribution now runs as a separate refinement worker before batch rollup** — attribution mutates the graph by creating at most one inferred `Participation` for an eligible LinkedIn identity, so it stays separate from rollup's read-and-summarize responsibility while still being orchestrated immediately before rollup for unrolled LinkedIn contacts.
- **Rollup eligibility now follows participation updates, not only interaction updates** — inferred or corrected `Participation` rows must retrigger contact rollup even when the linked interaction row itself did not change, so the scheduler treats `Participation.LastUpdatedUtc` as rollup evidence alongside `Interaction.LastUpdatedUtc`.
- **Calendar conversion now preserves zero-participant events for downstream filtering** — conversion should persist calendar interactions even when no organizer/attendee identity resolves, then refinement importance/privacy filtering decides visibility.
- **Contact-attribution agent should query visible interactions through `InteractionForQuery`** — attribution SQL guidance now points to the query-facing interaction view so confidential/irrelevant rows are not considered as first-meeting candidates.
- **Conversion should stay permissive and let refinement filter event visibility** — we intentionally avoid relevance/privacy filtering during conversion because broad public events can look sparse in raw attendee data and still be important later for attribution and rollup.
