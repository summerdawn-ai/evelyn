# Data Pipeline

This document describes Evelyn's current local-first pipeline from imported source material to the queryable relationship graph used by the app today. For the stage-three agentic behavior in more detail, see [ENRICHMENT.md](ENRICHMENT.md). For the table-level schema, see [DATAMODEL.md](DATAMODEL.md). For the behavior and intent of attributes and notes, see [ATTRIBUTES.md](ATTRIBUTES.md).

Sensitive source material stays local. Evelyn's active pipeline is:

- `raw.db` for imported Outlook and LinkedIn source data
- `derived.db` for contacts, interactions, participations, attributes, and workflow state
- `shared.db` for reusable cache data that is not part of the main relationship graph, currently cached public LinkedIn profiles

There is no active `clean.db` stage anymore. Convert and enrich write directly into `derived.db`, and query reads that same derived graph.

The active app wiring resolves `raw.db`, `derived.db`, and `shared.db` from `Evelyn:DataDirectory` at startup. Import, convert, and enrich do not take per-run raw-database path overrides.

---

## Stage 1 - Ingest (Deterministic)

Import raw Outlook and LinkedIn exports into `raw.db`.

- This stage stores source payloads only.
- The raw database is the source of truth for sensitive imported material.
- Re-running ingest is allowed; later stages rebuild from raw data rather than treating earlier derived rows as the source of truth.

**State after this stage:** raw source data only.

---

## Stage 2 - Convert (Deterministic)

Build the initial relationship graph in `derived.db` from raw data without any LLM involvement.

Overall orchestration lives in [`ConvertService`](../src/Summerdawn.Evelyn/Convert/ConvertService.cs).

### Contacts

1. Load the raw snapshot that will drive the rest of the pipeline run.
2. Convert usable Outlook contacts and LinkedIn connections into derived contacts and identities.
3. Migrate imported Outlook personal notes into `ContactNote` rows.
4. Derive deterministic contact-source date attributes from those seeded identities as `Date` attributes with relations such as:
   - `outlook-contact-created-on`
   - `linkedin-connected-on`
5. Store those contacts directly in the main derived contact tables.
6. Store the imported notes and deterministic source-date attributes directly on the contact rather than creating pseudo interactions.
7. Keep provisional contacts in place; there is no separate draft database.

Implementation: [`ConvertService`](../src/Summerdawn.Evelyn/Convert/ConvertService.cs) coordinates the stage and persists the initial derived graph.

### Interactions

1. Group email messages into conversation windows using deterministic gap rules.
2. Group LinkedIn inbox messages into conversation windows using the same general approach.
3. Project calendar events directly into derived interactions.
4. Persist the resulting interactions into `derived.db`.

Implementation: [`ContactSourceAttributeBuilder`](../src/Summerdawn.Evelyn/Convert/Contact/ContactSourceAttributeBuilder.cs) creates the deterministic contact source-date attributes, `ContactConverter` carries imported Outlook note text into contact-owned note rows, [`EmailConversationSplitter`](../src/Summerdawn.Evelyn/Convert/Email/EmailConversationSplitter.cs) groups raw email messages into conversation windows, [`EmailInteractionConverter`](../src/Summerdawn.Evelyn/Convert/Email/EmailInteractionConverter.cs) turns those windows into derived email interactions, [`LinkedInConversationSplitter`](../src/Summerdawn.Evelyn/Convert/LinkedIn/LinkedInConversationSplitter.cs) groups raw LinkedIn messages, [`LinkedInInteractionConverter`](../src/Summerdawn.Evelyn/Convert/LinkedIn/LinkedInInteractionConverter.cs) turns those windows into derived LinkedIn interactions, and [`EventInteractionConverter`](../src/Summerdawn.Evelyn/Convert/Event/EventInteractionConverter.cs) projects calendar events directly into derived interactions.

### Participations And Provenance

1. Create `Participation` rows for contacts that are already known from the source material.
2. Store a `SourceReference` on each interaction so later stages can reload the detailed raw context without copying raw payloads into `derived.db`.
3. Reset and rebuild the derived graph from the latest raw snapshot for each convert run.

Implementation: [`ConvertService`](../src/Summerdawn.Evelyn/Convert/ConvertService.cs) resets the derived state for the run and persists the rebuilt contacts, contact notes, contact attributes, interactions, and participations.

**State after this stage:** provisional contacts, imported contact notes, deterministic contact source-date attributes, collated interactions, and participations exist in `derived.db`, all built deterministically from `raw.db`.

---

## Stage 3 - Enrich, Filter, and Summarize (Agentic)

Run LLM-backed filtering and enrichment over the derived graph while reloading detailed source context from `raw.db`.

This stage happens in a fixed order:

1. interaction filtering and interaction enrichment
2. contact enrichment

Interaction enrichment runs first so any new contact-shaped entities discovered there are available to the same stage-three run.

Overall orchestration lives in [`EnrichService`](../src/Summerdawn.Evelyn/Enrich/EnrichService.cs).

### Interaction Filtering

For each collated interaction, Evelyn reloads the matching raw messages or event rows and runs a compact filter pass before doing any full enrichment.

1. Reload the derived interaction plus the relevant raw source material inside an interaction worker scope.
2. Build a compact filter prompt from that loaded context.
3. Run the **Privacy filter** to decide whether the interaction is private and should remain local but hidden from the user-facing graph.
4. Run the **Importance filter** for email and LinkedIn conversation interactions to decide whether the interaction is relevant enough to keep in the main graph.
5. Run the **Event importance filter** for calendar events to distinguish meaningful social or professional events from low-signal reminders, logistics, or personal task items.
6. If an interaction is filtered out, persist that decision in place in `derived.db` and keep the raw source data local for traceability.

Implementation: orchestration lives in [`EnrichService`](../src/Summerdawn.Evelyn/Enrich/EnrichService.cs), prompt construction is routed through [`InteractionPromptBuilder`](../src/Summerdawn.Evelyn/Enrich/InteractionPromptBuilder.cs), filter execution lives in [`InteractionFilter`](../src/Summerdawn.Evelyn/Enrich/InteractionFilter.cs), and the filter agents are defined by [`AgentKeys`](../src/Summerdawn.Evelyn/Agents/AgentKeys.cs) and configured in [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json).

### Interaction Enrichment

For each interaction that survives filtering, Evelyn performs the richer stage-three enrichment pass.

1. Reload the detailed raw context from `raw.db` using the stored `SourceReference`.
2. Recover directly observable participants from the raw source material and attach them deterministically where possible.
3. Build the full enrichment prompt from the interaction plus its reloaded source context.
4. Extract and return:
    - a privacy-safe **summary**
    - reusable **topic tags**
    - **participant candidates** for likely real people mentioned in the interaction
5. Persist the summary, topic attributes, and any new participations back into `derived.db`.
6. LLM-owned interaction attributes are replaced as a scoped set using the richer attribute shape (`Type`, `Relation`, `ObservedUtc`, `Stability`, `SourceKind`, `SourceMethod`).

These links are still stored as first-class `Participation` rows, with provenance kept on the participation itself.

Implementation: orchestration lives in [`EnrichService`](../src/Summerdawn.Evelyn/Enrich/EnrichService.cs), prompt construction is routed through [`InteractionPromptBuilder`](../src/Summerdawn.Evelyn/Enrich/InteractionPromptBuilder.cs), and agent execution lives in [`InteractionEnricher`](../src/Summerdawn.Evelyn/Enrich/InteractionEnricher.cs).

### Contact Enrichment

After the interaction pass, Evelyn enriches contacts.

1. Load the current derived contact together with any matching raw Outlook contact, matching raw LinkedIn connection, and cached public LinkedIn profile data.
2. Build one prompt from that combined evidence.
3. Extract a contact **summary** and reusable **topic tags**.
4. Write those results back into `derived.db`.
5. LLM-owned contact attributes are replaced as a scoped set using the same richer attribute shape.

Public LinkedIn profiles are loaded through the profile client and currently come from the persistent cache in `shared.db` in the default app wiring.

Implementation: orchestration lives in [`EnrichService`](../src/Summerdawn.Evelyn/Enrich/EnrichService.cs), prompt construction lives in [`ContactPromptBuilder`](../src/Summerdawn.Evelyn/Enrich/Contact/ContactPromptBuilder.cs), and agent execution lives in [`ContactEnricher`](../src/Summerdawn.Evelyn/Enrich/Contact/ContactEnricher.cs).

### Execution Model

- The current implementation is worker-based and runs interactions and contacts in parallel with a bounded degree of concurrency.
- Each work item gets its own DI scope and reloads only the raw source rows it needs.

**State after this stage:** `derived.db` contains filtered and enriched interactions plus enriched contacts; raw source material still lives only in `raw.db`, and cached public-profile payloads live in `shared.db`.

---

## Stage 4 - Query (Deterministic)

Query the derived relationship graph directly.

1. Execute SQL-backed queries directly against `derived.db`.
2. Keep query isolated from `raw.db` so sensitive source payloads are not part of the normal query surface.
3. Read from the same derived graph that convert and enrich update in place.

Implementation: [`QueryService`](../src/Summerdawn.Evelyn/Query/QueryService.cs), [`AIAgentFactory`](../src/Summerdawn.Evelyn/Agents/AIAgentFactory.cs), and [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json).

**State after this stage:** the current local relationship graph is ready for natural-language and SQL-backed query.

---

## Planned Later Stage - Cleanup / Finalization

A dedicated cleanup/finalization stage is still planned but is not implemented yet.

That later stage is expected to:

- reconcile provisional contacts against the full graph
- redirect or remove temporary scaffolding contacts when appropriate
- tighten the boundary between in-progress workflow rows and explicitly query-ready rows
- recalculate durable contact rollups after the full interaction history is available
