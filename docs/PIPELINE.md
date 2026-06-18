# Pipeline

This document describes the Evelyn pipeline. For the LLM agents, see [AGENTS.md](AGENTS.md).

## Overview

Sensitive source material stays local. The pipeline uses three local SQLite files:

- `raw.db` — imported source data from Outlook and LinkedIn; the source of truth for sensitive payloads
- `derived.db` — contacts, interactions, participations, attributes, and workflow state
- `shared.db` — reusable cache data that is not part of the main relationship graph, currently cached public LinkedIn profiles

The broad data flow is: source exports land in `raw.db`, conversion builds working entities in `derived.db`, refinement improves those entities, and query reads the resulting graph. What changes from the old model is the runtime. Instead of one strict stage pass, the pipeline is built from orchestrators that schedule scoped workers. That is what makes incremental updates, concurrent work, and controlled replay possible.

## Architecture

The pipeline separates orchestration, work execution, and agent reasoning. Orchestrators decide what should run. Workers act on one unit of data and write one coherent result. Agents are only used inside workers when semantic interpretation is needed.

This matters because imports overlap, source records change, and not every rerun should force the whole system through the same path again. The runtime should still have a readable sequence, but execution should be driven by worker eligibility rather than by one shared global stage.

### States and Eligibility

The target model should use entity-local state and freshness markers, not one shared linear state across the whole graph. A worker should run because a row is eligible for that worker, not because the entire pipeline has advanced to the next step.

That also means source references must carry enough information to tell whether a derived row still reflects the current source basis. If the source basis changes, the row becomes eligible again for conversion, refinement, or refresh.

### Initial Load and Incremental Update

Initial load and incremental update should use the same workers but different orchestration. Initial load is broad and batch-shaped. Incremental update is narrow and only schedules work for changed or newly relevant data.

Workers therefore need to be idempotent. Replaying the same source basis should not create duplicate rows, duplicate notes, or duplicate attributes.

For incremental reruns, a worker should usually be allowed to see its current output as prior state. Otherwise a small upstream change will keep rephrasing summaries and churn the user-visible result even when the underlying meaning has not changed. The better default is "keep the current result unless the new evidence materially changes it."

## Stages

- **Import:** During this stage, source exports are written into `raw.db` without mutating the derived graph. This stage is deterministic.
- **Conversion:** During this stage, raw source rows are projected into deterministic working entities in `derived.db`. This stage is deterministic.
- **Refinement:** During this stage, derived entities are updated in place by independent workers: interaction enrichment, contact enrichment, contact deduplication, and contact rollup. Interaction enrichment, contact enrichment, contact deduplication, and contact rollup are agentic where semantic judgment is needed, while deterministic guardrails still decide worker eligibility and hard safety checks.
- **Query:** During this stage, the resulting graph is read from `derived.db` and pipeline state is not mutated. Query is agentic.

## Import Stage

During this stage, source exports are written into `raw.db` and the derived graph is not touched. This stage is deterministic. Import should operate on source batches or files and should be safe to rerun over overlapping windows.

## Conversion Stage

During this stage, raw source rows are read and projected into working entities in `derived.db`. This stage is deterministic — no LLM involvement. Conversion should operate on source-scoped work items rather than only on full-database rebuilds. Each run resets and rebuilds the relevant derived state from the latest raw snapshot, so reruns are safe. Deterministic note and attribute projection also belongs here, such as imported Outlook notes and deterministic source-date attributes.

## Refinement Stage

During this stage, derived entities are updated in place. Refinement is not a single pass — it is a set of independent workers that each act on one eligible work item and write one coherent result. The workers are described below.

### Interaction Enrichment

Interaction enrichment acts on one derived interaction at a time. It reloads only the raw context needed for that interaction and produces one coherent interaction-local update.

- **Worker:** `InteractionEnrichmentWorker`
- **Scope:** one derived interaction
- **Criteria / Eligibility:** currently scheduled for interactions with `NeedsEnrichment = true` and an enrichable interaction type; malformed source references are skipped inside the worker
- **Input:** `interactionId`
- **Loaded Context:** the tracked interaction aggregate, existing participations and linked contacts, the parsed source reference, raw source content for that source reference, and raw participant candidates extracted from that content
- **Work:** reload raw context, filter for privacy and relevance, invoke the conversation- or event-enrichment agent for surviving interactions, resolve or create interaction-participant identities from deterministic raw participant data, add event-only agent-suggested mention participations when needed, replace generated interaction topic attributes, and write the interaction summary plus final processing state
- **Output:** updated `Interaction.Summary`, generated interaction topic attributes, added participations, and any newly created or resolved interaction identities needed for those participations
- **Post-Condition:** the interaction ends in `Filtered` when it is filtered for privacy or irrelevance; otherwise it ends in `Enriched`

### Contact Enrichment

Contact enrichment acts on one contact from contact-local source material such as Outlook contact data, LinkedIn connection data, imported contact notes, and cached public profile data. It produces the relatively stable "who this person is" view, not the evolving "what you have recently been discussing with them" view.

Because this worker depends on contact-local source material rather than on enriched interactions, it can be scheduled independently of interaction enrichment. The main exclusion is interaction-only unresolved identities that do not yet have a canonical contact with source-backed profile material to enrich.

This split probably wants a matching data-model boundary. The stable source-backed summary and the interaction-derived summary should be separate fields or separately owned outputs, then composed at read time into the full user-facing contact summary. That lets source-profile enrichment rerun without constantly rewriting relationship-history text, and lets interaction rollup rerun without thrashing the stable profile description.

- **Worker:** `ContactEnrichmentWorker`
- **Scope:** one derived contact with source-backed profile material
- **Criteria / Eligibility:** the contact has source-backed material that can support contact-local enrichment and its source-profile result is missing or stale; unresolved interaction-only identities are out of scope for this worker
- **Input:** `contactId`
- **Loaded Context:** the tracked contact aggregate and identities, raw Outlook contact data, raw LinkedIn connection data, cached or live public LinkedIn profile data, imported contact notes, and optionally the current source-backed summary and attributes when rerunning incrementally
- **Work:** review source-backed contact material only, decide whether the current source-profile summary still holds, and write the stable contact profile result without depending on interaction history
- **Output:** source-backed contact summary, source-backed notes when needed, and source-backed contact-owned attributes
- **Post-Condition:** the contact has a current source-profile enrichment result and does not need this worker again until its source-backed material changes

### Contact Deduplication

Contact deduplication decides whether one unresolved identity should be attached to an existing contact, promoted into a new contact, deleted, or left for later. It owns identity resolution, not profile enrichment or relationship rollup, and should stay separate from both contact enrichment and contact rollup.

Global scheduling can still overlap with other workers, but for any specific unresolved identity the deduplication boundary should settle before interaction-derived rollup writes contact-owned relationship output. Rolling interaction evidence up onto contacts before identity assignment would force later re-enrichment and rollup repairs that should really happen once on the final owning contact.

- **Worker:** `ContactDeduplicationWorker`
- **Scope:** one unresolved identity; the agent can investigate possible matches through SQL tool calls
- **Criteria / Eligibility:** the identity has `ContactId IS NULL`; identities with any still-unenriched interactions are skipped for now and stay eligible for a later rerun
- **Input:** `identityId`
- **Loaded Context:** the unresolved identity and its visible enriched interactions, plus a constrained schema surface for SQL investigation
- **Work:** ask the deduplication agent whether to attach, promote, or delete, with the agent discovering possible target contacts via `execute_sql`; then either set `ContactIdentity.ContactId`, create a new contact and attach the identity to it, or remove the unresolved identity. Protected identity types can still reject invalid delete decisions and fail the work item for later review.
- **Output:** canonical contact assignment for the identity, cleaned-up orphaned unresolved identities, and downstream enrichment/rollup flags that later workers can trust
- **Post-Condition:** downstream work sees one contact owner for the current graph state, while identities that still depend on unenriched interaction evidence remain queued for a later dedup pass

### Contact Rollup

Contact rollup is the interaction-derived contact worker. It runs after interaction enrichment has produced interaction-local summaries, notes, attributes, and participations, and after deduplication has established which contact should own the result. It updates the evolving relationship view of one canonical contact from the enriched interaction history.

This is where interaction propagation belongs. A contact can accumulate durable facts, recent-topic signals, relationship cues, and user-facing summary text from the interactions linked to that contact. That result should stay separate from source-profile enrichment so the system can preserve a stable "who this person is" summary alongside a dynamic "what your relationship with them currently looks like" summary.

Incremental reruns matter here. The worker should be able to see the current interaction-derived summary, notes, and attributes as prior state, plus the newly relevant interactions, and decide that no material change is needed. That is the cleanest way to avoid rewriting the contact story every time an email thread gets one more message.

- **Worker:** `ContactRollupWorker` (proposed)
- **Scope:** one canonical contact plus the enriched interactions that currently belong to that contact
- **Criteria / Eligibility:** the contact has newly enriched, updated, deduplicated, or otherwise newly relevant interaction evidence that could change its interaction-derived contact view
- **Input:** `contactId`
- **Loaded Context:** the canonical contact, its source-backed enrichment result, its current interaction-derived summary and attributes, linked enriched interactions, relevant contact and interaction notes, and the current rollup result when rerunning incrementally
- **Work:** review interaction evidence for that contact, decide how the interaction-derived contact view should change, update the dynamic relationship summary, and write contact-owned notes and attributes whose provenance is interaction-derived
- **Output:** interaction-derived contact summary, interaction-derived contact notes, and interaction-derived contact-owned attributes
- **Post-Condition:** the contact has a current rollup over its enriched interaction history and does not need this worker again until relevant interaction evidence changes

## Query Stage

During this stage, the resulting graph is read from `derived.db`. Query consumes the graph and is not part of the mutation pipeline.
