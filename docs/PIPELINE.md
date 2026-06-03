# Data Pipeline

This document describes Evelyn's current local-first pipeline from imported source material to a queryable relationship graph. For the agentic stage in more detail, see [ENRICHMENT.md](ENRICHMENT.md).

## Data stores

Evelyn currently uses three local SQLite databases:

| File | Purpose |
|---|---|
| `raw.db` | Sensitive source material imported from Outlook and LinkedIn |
| `derived.db` | Contacts, interactions, participations, attributes, and workflow state used by convert, enrich, and query |
| `shared.db` | Reusable cache data that is not part of the main relationship graph, currently public LinkedIn profile cache entries |

`clean.db` is obsolete legacy state and is not part of the active pipeline anymore.

---

## Stage 1 - Ingest (deterministic)

Import raw Outlook and LinkedIn exports into `raw.db`.

- This stage stores source payloads only.
- The raw database is the source of truth for sensitive material.
- Re-running ingest is allowed; later stages rebuild from raw data rather than mutating raw records in place.

**State after this stage:** raw source data only.

---

## Stage 2 - Convert (deterministic, in place)

Convert raw source data into initial derived contacts, interactions, and participations inside `derived.db`.

### Inputs

`ConvertService` asks the raw repository for a `RawEnrichmentSnapshot`, which contains the source rows needed by the stage-two and stage-three pipeline.

### Contacts

- `ContactConverter` converts usable Outlook contacts and LinkedIn connections into derived contacts plus identities.
- `ContactManager` owns contact lookup and write-through creation during the run.
- Contacts created at this stage are kept in the main `Contact` table even before final cleanup exists.

### Seed interactions

`ContactSeedInteractionBuilder` creates synthetic interactions for source facts that are useful later even without message text:

- `OutlookContactCreated`
- `LinkedInConnectionCreated`

### Source-specific interactions

- `EmailConversationSplitter` groups raw email messages into conversation windows using deterministic gap rules.
- `LinkedInConversationSplitter` does the same for LinkedIn inbox messages.
- `EventInteractionConverter` projects calendar events directly.
- `EmailInteractionConverter`, `LinkedInInteractionConverter`, and `EventInteractionConverter` create derived `Interaction` rows plus `Participation` rows.

### Persistence model

- Derived rows are written directly into `derived.db`; there is no separate draft database.
- Contacts and interactions carry workflow state in place.
- Interactions created by convert are stored with raw `SourceReference` values so enrichment can reload the detailed source context later without copying raw payloads into the derived database.

**State after this stage:** provisional contacts, collated interactions, and provenance-carrying participations exist in `derived.db`.

---

## Stage 3 - Enrich (agentic, in place)

Run LLM-backed filtering and enrichment over the derived graph while reloading detailed source context from the raw snapshot.

### Interaction pass

`EnrichService` first loads collated interactions from `derived.db` and processes them one by one.

For each interaction:

1. Parse the stored `SourceReference`.
2. Reload the relevant raw messages or event rows from the raw snapshot.
3. Run the filtering step.
4. If the interaction survives filtering, build the enrichment prompt.
5. Persist the updated summary, topic attributes, and any new participations back into `derived.db`.

### Filtering

The filtering step marks interactions in place as filtered when they are private or irrelevant.

- Private interactions remain local but should stay out of the user-facing query graph.
- Unimportant interactions remain stored for traceability but are explicitly flagged.

### Participant handling

For surviving interactions, enrichment may add more graph structure:

- deterministic participations recovered from the raw source rows
- suggested contacts returned by the LLM as likely real people mentioned in the interaction

Those links are still stored as first-class `Participation` rows, with provenance preserved on the participation rather than on a temporary contact object.

### Contact pass

After interaction enrichment, `EnrichService` runs a separate contact-enrichment pass.

- Inputs come from the derived contact, matching raw Outlook contact, matching raw LinkedIn connection, and optional public LinkedIn profile data.
- Public LinkedIn profiles are looked up through `ILinkedInProfileClient`, which currently uses only the persistent `shared.db` cache in the default app wiring.
- Contact enrichment writes structured summaries and topic-style attributes back into `derived.db`.

### Execution model

The current implementation is single-process and effectively serial through the interaction loop. The design intentionally keeps each interaction as an independent unit so this stage can be parallelized later.

**State after this stage:** `derived.db` contains filtered and enriched interactions plus enriched contacts, while raw source material still lives only in `raw.db` and cached public-profile payloads live in `shared.db`.

---

## Stage 4 - Query (deterministic)

`QueryService` and the query agent execute SQL directly against `derived.db`.

- Query does not read from `raw.db`.
- Query does not depend on the legacy clean database.
- The main query graph is the same derived graph that convert and enrich update in place.

**State after this stage:** the user can query the derived relationship graph in natural language.

---

## Planned later stage: cleanup / finalization

A dedicated cleanup/finalization stage is still planned but is not implemented yet.

That later stage is expected to:

- reconcile provisional contacts against the full graph
- redirect or remove temporary scaffolding contacts when appropriate
- tighten the boundary between in-progress workflow rows and explicitly query-ready rows
- recalculate durable contact rollups after the full interaction history is available
