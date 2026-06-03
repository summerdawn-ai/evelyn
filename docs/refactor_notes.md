# Refactor Notes

Working notes for the pipeline refactor. These notes capture decisions made during design discussion before the final architecture is folded into the permanent docs.

---

## Data model

### Interactions and contacts

- Keep **two databases**:
  - **Raw database** for imported source data.
  - **Derived database** for derived entities and workflow state.
- Do **not** introduce a separate third "draft entities" database.
- Do **not** introduce separate entity types just because a row is still in progress. Instead, write collated `contacts` and `interactions` **directly into the derived database** and move them through workflow states **in place**.
- `contacts` and `interactions` may exist before they are query-ready.
- Querying must therefore go through **filtered views** or equivalent query surfaces that only expose rows that are ready and visible.
- Candidate / inferred contacts may live in the same `contacts` table as resolved contacts, provided the status / level / visibility model is explicit.
- Merged temporary candidate contacts may be **hard deleted** once all references have been redirected and provenance has been preserved on the link entity.
- Contact-level rollups such as strength score, strength label, category, and summary are derived data and should be recalculated when the linked interaction history changes.
- The derived database must stay free of raw or private payloads. Interaction rows may keep only an opaque **`SourceReference`** string that is sufficient to reload the relevant raw source later; they must not store serialized raw-source payloads.
- Raw source IDs from Microsoft exports must be treated as **case-sensitive**. They can differ only by letter casing, so any dictionaries or caches keyed by source IDs must use ordinal, case-sensitive comparison.

### State model

- Avoid one overloaded `state` field that tries to mean everything.
- Use a **processing state** when the value represents a workflow progression.
- Use **boolean flags** only when the value is genuinely independent, for example confidentiality or irrelevance on an interaction.
- The derived database is therefore both:
  - the home of the canonical queryable rows, and
  - the place where provisional rows live while the pipeline is still working on them.

### Naming

- For the **derived database**, use:
  - singular **PascalCase** table names
  - **PascalCase** column names
  - one file per C# type
- For configuration values such as SQLite database paths, prefer the **options pattern** over
  injecting raw strings or numbers. A future cleanup can introduce a shared
  `SqliteRepositoryOptions` type and resolve named options per repository once the legacy
  repositories are no longer constraining the base-class shape.
- Table names should match the entity type names, for example:
  - `Contact`
  - `ContactIdentity`
  - `Interaction`
  - `Participation`
  - `InteractionAttribute`
- Primary keys are named `Id`.
- Foreign keys are named after the target entity plus `Id`, for example `ContactId`.
- IDs are stored as strings so the pipeline can use GUID-based identifiers without collision risk when data is later merged elsewhere.
- Enum-like values should be stored as their **string values**, not integer ordinals.
- EF Core with the official SQLite provider is a viable medium-term direction for the derived
  database and is well-supported by Microsoft, but it is **deferred for this refactor**.
- For now, the derived database refactor should continue with **plain records** and repository
  code so we can reshape the pipeline without also taking on EF Core's behavior and migration to
  its programming model.
- Revisit EF Core later if arbitrary querying or graph persistence becomes a real blocker with the
  plain-record approach.

### Links

- Promote the interaction-contact join to a **first-class entity** rather than treating it as a thin many-to-many table.
- Working name: **Participation**.
- A participation row should carry provenance such as:
  - `interaction_id`
  - `contact_id`
  - `link_kind`
  - `confidence`
  - `evidence`
  - `source_method`
  - any source-specific notes needed for traceability
- Provenance should live on the participation row, not on temporary candidate contacts.
- When a candidate contact is resolved to a canonical contact, the participation rows are updated or recreated to point to the canonical contact while preserving the original provenance.
- After that redirect, the temporary candidate contact can be hard deleted.

---

## Pipeline stages

### Stage 1 - Ingest

- Import Outlook / LinkedIn data into the raw database.
- The raw database remains the source of truth for sensitive source material.

### Stage 2 - Convert (deterministic, in place)

- Build initial `contacts`, `interactions`, and `participations` directly in the derived database.
- Do this **in place** rather than writing to separate draft tables.
- Source-specific converters can work independently, for example:
  - email conversations
  - LinkedIn conversations
  - calendar events
- The convert stage should attach enough raw source references so later stages can reload source context as needed.
- Contacts may be created in provisional / candidate form at this stage.
- Interactions created at this stage are not automatically queryable.
- To stay behaviorally close to the current clean projection, the first implementation of stage-two
  email / LinkedIn / calendar conversion resolves participants only against already-seeded source
  contacts. The contact manager still supports provisional contact creation, but deterministic
  interaction conversion does not currently create new candidate contacts from unmatched
  participants.

### Stage 3 - Interaction and contact enrichment

- Work through interactions already created in the derived database.
- Run privacy / importance filtering and LLM summarization against those interactions.
- This stage can be parallelized **per interaction**.
- The stage may add:
  - summaries
  - topic tags
  - inferred participants
  - new provisional / candidate contacts
- Private or unimportant interactions stay stored locally but are marked hidden / discarded for query purposes.
- After interaction enrichment has had a chance to create new provisional contacts, run a separate contact-enrichment block over contacts that have usable Outlook notes and/or LinkedIn profile data.
- Public LinkedIn profile data is loaded through a cache-backed profile manager so the stage can reuse previously fetched profiles and only call the external API on cache misses.

### Stage 4 - Contact cleanup and finalization

- Resolve provisional contacts against the full interaction history now available in the derived database.
- Repoint or recreate participation rows toward the canonical contact rows.
- Hard delete temporary merged candidate contacts once they are no longer referenced.
- Recompute contact rollups such as:
  - strength score
  - strength label
  - category
  - summary
- Mark contacts and interactions queryable once their blocking workflow conditions are cleared.

### Stage 5 - Additional public enrichment

- Additional public-data enrichment is still a later stage, but LinkedIn public profile loading is now used opportunistically during stage-three contact enrichment when a contact already has a LinkedIn profile identity.

### Stage 6 - Query / publish

- Query should run only against the query-ready subset of the derived database.
- Base tables may contain provisional, filtered, merged, or hidden rows, so the query layer must use filtered views or an equivalent abstraction.

---

## Actors

Working list of the main logic units to build during the refactor.

| Actor | Responsibility |
|---|---|
| Pipeline Orchestrator | Runs the stages in order and coordinates the workers. |
| Convert Service | Runs stage-two conversion from the raw database into the derived database and coordinates the converters. |
| Contact Manager | Shared contact lookup / resolution helper used during conversion and enrichment. Owns the in-memory contact indexes, resolves known contacts, creates provisional contacts, and keeps cache and database in sync. |
| Email Interaction Converter | Reads raw email data and creates initial derived interactions / participations for email conversations. |
| LinkedIn Interaction Converter | Reads raw LinkedIn messages and creates initial derived interactions / participations for LinkedIn conversations. |
| Event Interaction Converter | Reads raw calendar data and creates initial derived interactions / participations for events. |
| Interaction Enricher | Runs filtering and LLM enrichment for one interaction at a time and writes the results back in place. |
| Contact Cleanup | Resolves provisional contacts, redirects participations, recalculates contact rollups, and removes merged temporary contacts. |
| Public Profile Enricher | Optional later-stage actor that enriches resolved contacts with public profile data. |

### Contact Manager

- Working name: **Contact Manager**.
- Used during conversion and interaction enrichment.
- Provides contact lookup / resolution against an in-memory index.
- Creates provisional contacts when no acceptable match exists.
- Writes through to the database and keeps the cache synchronized.
- Does **not** own later cleanup / consolidation work across the complete graph.

### Contact cleanup

- Separate from the Contact Manager.
- Runs after more interaction history and enrichment data are available.
- Decides whether provisional contacts should:
  - stay as-is,
  - be promoted,
  - be merged into a canonical contact,
  - or be removed.

---

## Working assumptions

- Single-process execution is acceptable for now.
- We can assume a static environment while the pipeline run is working.
- Parallelism is mainly useful for:
  - source-specific conversion workers, and
  - per-interaction enrichment workers.
- Correctness, debuggability, and small logic units are more important than maximizing parallelism immediately.
- Future incremental runs should prefer **repository-level get-or-create / upsert methods** keyed
   by external source IDs so converters can stay deterministic and not become tightly coupled to
   database existence checks.

## External client boundaries

- External-data clients should expose a **normalized typed result**, not raw provider JSON as their main contract.
- The client is the translation boundary for provider-specific payloads and should map them into stable Evelyn-facing types.
- A normalized client result may still carry the original raw JSON for provenance, caching, or debugging, but callers should not need to understand the provider response shape.
- Cache managers and orchestration services should therefore focus on lookup, persistence, and flow control rather than duplicating provider parsing logic.
- Treat this as the default design rule for future external clients, not just the LinkedIn public-profile client.

---

## Attribute deletion strategy

- When enrichment is re-run for an existing interaction, the current implementation deletes the
  `Topic` and `LlmEnriched` interaction attributes for that interaction and re-inserts them as a
  unit from the latest result.
- This keeps the stage-three summary/topic projection internally consistent without yet introducing
  a broader attribute life-cycle model.
- Once multiple enrichment sources start contributing interaction attributes, we should introduce an
  **AttributeChangeLog** (or equivalent) so attribute removals are explicit and auditable rather
  than being implied by one source overwriting another.
- **TODO:** define that change-log schema when multi-source attribute enrichment is introduced.
