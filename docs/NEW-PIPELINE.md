# New Pipeline

This document describes the target pipeline for Evelyn. [`PIPELINE.md`](PIPELINE.md) remains the reference for the current implementation.

## Overview

The broad data flow stays the same: source exports land in `raw.db`, conversion builds working entities in `derived.db`, enrichment improves those entities, and query reads the resulting graph. What changes is the runtime model. Instead of one strict stage pass, the new pipeline is built from orchestrators that schedule scoped workers. That is what makes incremental updates, concurrent work, and controlled replay possible.

## Architecture

The pipeline separates orchestration, work execution, and agent reasoning. Orchestrators decide what should run. Workers act on one unit of data and write one coherent result. Agents are only used inside workers when semantic interpretation is needed.

This matters because imports overlap, source records change, and not every rerun should force the whole system through the same path again. The runtime should still have a readable sequence, but execution should be driven by worker eligibility rather than by one shared global stage.

### States and Eligibility

The target model should use entity-local state and freshness markers, not one shared linear state across the whole graph. A worker should run because a row is eligible for that worker, not because the entire pipeline has advanced to the next step.

That also means source references must carry enough information to tell whether a derived row still reflects the current source basis. If the source basis changes, the row becomes eligible again for conversion, enrichment, or refresh.

### Initial Load and Incremental Update

Initial load and incremental update should use the same workers but different orchestration. Initial load is broad and batch-shaped. Incremental update is narrow and only schedules work for changed or newly relevant data.

Workers therefore need to be idempotent. Replaying the same source basis should not create duplicate rows, duplicate notes, or duplicate attributes.

For incremental reruns, a worker should usually be allowed to see its current output as prior state. Otherwise a small upstream change will keep rephrasing summaries and churn the user-visible result even when the underlying meaning has not changed. The better default is "keep the current result unless the new evidence materially changes it."

## Stages

- **Import stage:** writes source exports into `raw.db` without mutating the derived graph.
- **Convert stage:** projects raw source rows into deterministic working entities in `derived.db`.
- **Interaction Enrichment stage:** enriches one derived interaction at a time and can add participations plus candidate contacts.
- **Contact Enrichment stage:** enriches one contact from source-backed profile material and produces the stable profile view.
- **Contact Deduplication stage:** resolves whether contact candidates should stay separate or merge into a canonical contact.
- **Contact Rollup stage:** projects enriched interaction history back onto the canonical contact as the dynamic relationship view.
- **Query stage:** reads the resulting graph from `derived.db` and does not mutate pipeline state.

## Import Stage

Import writes source exports into `raw.db` and does not mutate the derived graph. It should operate on source batches or files and should be safe to rerun over overlapping windows.

## Convert Stage

Convert reads raw source rows and projects them into working entities in `derived.db`. It should operate on source-scoped work items, not only on full-database rebuilds. Deterministic note and attribute projection also belongs here, such as imported Outlook notes and deterministic source-date attributes.

## Interaction Enrichment Stage

Interaction enrichment is already close to the target worker model. It acts on one derived interaction, reloads only the raw context needed for that interaction, and produces one coherent interaction-local update.

- **Worker:** `InteractionEnrichmentWorker`
- **Scope:** one derived interaction
- **Criteria / Eligibility:** currently scheduled for interactions with `NeedsEnrichment = true` and an enrichable interaction type; malformed source references are skipped inside the worker
- **Input:** `interactionId`
- **Loaded Context:** the tracked interaction aggregate, existing participations and linked contacts, the parsed source reference, raw source content for that source reference, and raw participant candidates extracted from that content
- **Work:** reload raw context, filter for privacy and relevance, invoke the interaction-enrichment agent for surviving interactions, resolve or create contacts from deterministic raw participants and agent-suggested contacts, add missing participations, replace generated interaction topic attributes, and write the interaction summary plus final processing state
- **Output:** updated `Interaction.Summary`, generated interaction topic attributes, added participations, and any newly created or resolved contacts needed for those participations
- **Post-Condition:** the interaction ends in `Filtered` when it is filtered for privacy or irrelevance; otherwise it ends in `Enriched`

## Contact Enrichment Stage

Contact enrichment should stay separate from interaction-derived rollup. Its job is to enrich one contact from contact-local source material such as Outlook contact data, LinkedIn connection data, imported contact notes, and cached public profile data. That output is the relatively stable "who this person is" view, not the evolving "what you have recently been discussing with them" view.

Because this worker depends on contact-local source material rather than on enriched interactions, it can be scheduled independently of interaction enrichment. The main exclusion is interaction-only suggested contacts that do not yet have source-backed profile material to enrich.

This split probably wants a matching data-model boundary. The stable source-backed summary and the interaction-derived summary should be separate fields or separately owned outputs, then composed at read time into the full user-facing contact summary. That lets source-profile enrichment rerun without constantly rewriting relationship-history text, and lets interaction rollup rerun without thrashing the stable profile description.

- **Worker:** `ContactEnrichmentWorker`
- **Scope:** one derived contact with source-backed profile material
- **Criteria / Eligibility:** the contact has source-backed material that can support contact-local enrichment and its source-profile result is missing or stale; interaction-only suggested contacts are out of scope for this worker
- **Input:** `contactId`
- **Loaded Context:** the tracked contact aggregate and identities, raw Outlook contact data, raw LinkedIn connection data, cached or live public LinkedIn profile data, imported contact notes, and optionally the current source-backed summary and attributes when rerunning incrementally
- **Work:** review source-backed contact material only, decide whether the current source-profile summary still holds, and write the stable contact profile result without depending on interaction history
- **Output:** source-backed contact summary, source-backed notes when needed, and source-backed contact-owned attributes
- **Post-Condition:** the contact has a current source-profile enrichment result and does not need this worker again until its source-backed material changes

## Contact Deduplication Stage

Contact deduplication decides whether multiple derived contacts should be merged, redirected, or kept separate. It should stay separate from both contact enrichment and contact rollup because it owns identity resolution and merge semantics, not semantic summarization.

Global scheduling can still overlap with other workers, but for any specific contact lineage the deduplication boundary should settle before interaction-derived rollup writes contact-owned relationship output. Rolling interaction evidence up onto contacts before deduplication would force later merge logic to reconcile competing summaries, notes, and attributes that should really have been written once to the canonical contact.

- **Worker:** `ContactDeduplicationWorker` (proposed)
- **Scope:** one candidate contact evaluated against possible existing matches
- **Criteria / Eligibility:** the contact is newly created or has new identity evidence that could change whether it should stand alone, merge into another contact, or become the canonical contact for a group
- **Input:** `contactId`
- **Loaded Context:** the candidate contact, its identities and source-backed evidence, linked participations, and a bounded set of possible matching contacts with their identifying evidence
- **Work:** determine whether the candidate should remain separate, merge into an existing contact, or become the canonical contact; then redirect or preserve linked state according to explicit merge rules
- **Output:** canonical contact assignment, redirected links and identities where needed, and merge state that downstream workers can trust
- **Post-Condition:** downstream work sees one canonical contact owner for the surviving graph state, even when several provisional contacts were considered during matching

## Contact Rollup Stage

Contact rollup is the interaction-derived contact worker. It runs after interaction enrichment has produced interaction-local summaries, notes, attributes, and participations, and after deduplication has established which contact should own the result. Its job is to update the evolving relationship view of one canonical contact from the enriched interaction history.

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

Query reads the resulting graph from `derived.db`. It consumes the graph; it is not part of the mutation pipeline.
