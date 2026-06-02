# Refactor Pipeline

This document describes the **refactored target pipeline** that we want to build next. It intentionally differs from [PIPELINE.md](PIPELINE.md) in one important way: we no longer plan to introduce a separate draft-entity layer. Instead, we work **in place** inside the derived database and use workflow state to distinguish provisional rows from query-ready rows.

The old [PIPELINE.md](PIPELINE.md) remains as a historical design document while this refactor is in progress.

---

## Core model

- Keep **two databases**:
  - **raw database** for imported source material
  - **derived database** for derived contacts, interactions, links, and workflow state
- Store provisional and final derived entities in the **same derived database**.
- Prefer **derived database** over **working database** as the term because this database contains both in-progress workflow rows and durable derived/queryable entities.
- Treat readiness as a **state**, not as a separate entity type.
- Query must use only the subset of rows that are explicitly marked ready / visible.

---

## Stage 1 - Ingest (deterministic)

Pull raw data from Outlook and LinkedIn into the raw local database.

- Data at this stage is sensitive.
- Users may still use source-side filters to narrow what is ingested.

**State after this stage:** raw data only.

---

## Stage 2 - Convert (deterministic, in place)

Create initial derived contacts, interactions, and participations directly in the derived database.

### Interactions

- Group emails into interaction-level email conversations.
- Group LinkedIn messages into interaction-level LinkedIn conversations.
- Project calendar events into interaction-level calendar interactions.
- Store raw source references so later stages can reload detailed source context.
- Mark these interactions as stage-two derived rows, not yet query-ready.

### Contacts

- Seed contacts from usable Outlook contacts.
- Seed contacts from LinkedIn connections.
- Reuse or create provisional contacts during conversion through a shared contact manager.
- Keep contacts in the derived database even when they are still provisional.

### Participations

- Create first-class interaction-contact links that carry provenance.
- The participation entity should capture not just that a contact is linked, but also how and why.

**State after this stage:** provisional contacts and interactions exist in the derived database, but they are not automatically queryable.

---

## Stage 3 - Enrich, summarize, and filter (agentic)

Run filtering and LLM enrichment against the stage-two interactions already stored in the derived database.

### Filtering

- Apply privacy filtering.
- Apply importance filtering where appropriate.
- Keep filtered interactions locally, but mark them hidden / discarded so they do not appear in query results.

### Enrichment

- Produce privacy-safe summaries.
- Produce reusable topic tags.
- Extract participant hints / inferred participants from the interaction content.
- Create or update provisional contacts when enrichment yields new contact-shaped entities.

### Execution model

- This stage should be parallelizable **per interaction**.
- The worker model does not require a separate draft database; it works against in-place workflow rows.

**State after this stage:** interactions are filtered and enriched in place; some contacts and links may still be provisional and still need cleanup.

---

## Stage 4 - Resolve and finalize (deterministic)

Use the full interaction history now available in the derived database to resolve provisional contacts and finalize the queryable graph.

### Contact cleanup

- Revisit provisional contacts in light of the complete interaction history.
- Match them deterministically to canonical contacts when possible.
- Promote surviving provisional contacts when they should become canonical contacts.
- Hard delete temporary contacts that were only scaffolding after their links have been redirected.

### Participation cleanup

- Repoint or recreate participation rows so they reference the canonical contact rows.
- Preserve provenance on the participation rows.

### Contact rollups

- Recalculate deterministic contact-level fields such as:
  - relationship strength score
  - relationship strength label
  - category
  - summary

### Visibility

- Mark contacts and interactions queryable only when their workflow conditions are satisfied.

**State after this stage:** the derived database contains query-ready contacts and interactions plus non-queryable local rows that remain hidden for workflow or privacy reasons.

---

## Stage 5 - Public profile enrichment (optional later stage)

Fetch public profile data for resolved contacts and store it in the derived database.

- This is not required for the core convert / enrich / finalize loop.
- It should enrich already-resolved contacts rather than block the primary pipeline.

**State after this stage:** resolved contacts may have additional public metadata attached.

---

## Stage 6 - Query / publish (deterministic)

Expose only the query-ready subset of the derived database.

- Query should run through filtered views or an equivalent abstraction layer.
- Base tables may still contain:
  - provisional rows
  - filtered / hidden interactions
  - merged or replaced rows pending cleanup rules

**State after this stage:** only the intended queryable data is exposed outside the local workflow.

---

## Worker shape

The current preferred worker shape is:

1. source-specific converters
2. interaction enrichment workers
3. contact cleanup / finalization workers

For now, the intended source-specific converters are:

- Email Interaction Converter
- LinkedIn Interaction Converter
- Event Interaction Converter

And the key shared helper is:

- **Contact Manager** - owns contact lookup / provisional creation and keeps the in-memory index and database synchronized during conversion and enrichment.

The later graph-cleanup step is intentionally separate:

- **Contact Cleanup** - resolves, promotes, merges, and removes temporary contacts once the broader interaction history is available.
