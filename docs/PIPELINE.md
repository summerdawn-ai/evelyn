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

That also means each derived row needs enough source-basis information to tell whether it still reflects the current upstream material. In practice, the stable raw lookup key and the freshness/version marker should stay separate: `SourceReference` remains the stable pointer back to raw context, while version or basis fields decide whether the row needs conversion, refinement, or refresh again.

### Initial Load and Incremental Update

Initial load and incremental update should use the same workers but different orchestration. Initial load is broad and batch-shaped. Incremental update is narrow and only schedules work for changed or newly relevant data.

Workers therefore need to be idempotent. Replaying the same source basis should not create duplicate rows, duplicate notes, or duplicate attributes.

For incremental reruns, a worker should usually be allowed to see its current output as prior state. Otherwise a small upstream change will keep rephrasing summaries and churn the user-visible result even when the underlying meaning has not changed. The better default is "keep the current result unless the new evidence materially changes it."

## Stages

- **Import:** During this stage, source exports are written into `raw.db` without mutating the derived graph. This stage is deterministic.
- **Conversion:** During this stage, raw source rows are projected into deterministic working entities in `derived.db`. This stage is deterministic.
- **Refinement:** During this stage, derived entities are updated in place by independent workers: interaction enrichment, contact enrichment, contact deduplication, contact attribution, and contact rollup. Interaction enrichment, contact enrichment, contact deduplication, contact attribution, and contact rollup are agentic where semantic judgment is needed, while deterministic guardrails still decide worker eligibility and hard safety checks.
- **Query:** During this stage, the resulting graph is read from `derived.db` and pipeline state is not mutated. Query is agentic.

## Import Stage

During this stage, source exports are written into `raw.db` and the derived graph is not touched. This stage is deterministic. Import should operate on source batches or files and should be safe to rerun over overlapping windows.

## Conversion Stage

During this stage, raw source rows are read and projected into working entities in `derived.db`. This stage is deterministic — no LLM involvement. Conversion should operate on source-scoped work items rather than only on one monolithic raw snapshot. The current runtime still does a full derived reset first, but it now reaches that rebuild through per-source workers so later incremental conversion can reuse the same worker seams. Deterministic note and attribute projection also belongs here, such as imported Outlook notes and deterministic source-date attributes.

Conversion intentionally does **not** decide whether a calendar event is relevant, private, or query-worthy. Even zero-participant events are kept so stage-three enrichment can inspect richer context before filtering them out. That avoids dropping broad events such as public meetups or conferences too early, before attribution or rollup has a chance to use them.

## Refinement Stage

During this stage, derived entities are updated in place. Refinement is not a single pass — it is a set of independent workers that each act on one eligible work item and write one coherent result. The workers are described below.

### Interaction Enrichment

Interaction enrichment acts on one derived interaction at a time. It reloads only the raw context needed for that interaction and produces one coherent interaction-local update.

- **Worker:** `InteractionEnrichmentWorker`
- **Scope:** one derived interaction
- **Criteria / Eligibility:** currently scheduled for interactions with `NeedsEnrichment = true` and an enrichable interaction type; malformed source references are skipped inside the worker
- **Input:** `interactionId`
- **Loaded Context:** the tracked interaction aggregate, existing participations and linked contacts, the parsed source reference, raw source content for that source reference, and raw participant candidates extracted from that content
- **Work:** reload raw context, filter for privacy and relevance, invoke the conversation- or event-enrichment processor for surviving interactions, resolve or create interaction-participant identities from deterministic raw participant data, add event-only agent-suggested mention participations when needed, replace generated interaction topic attributes, and write the interaction summary plus final processing state
- **Output:** updated `Interaction.Summary`, generated interaction topic attributes, added participations, and any newly created or resolved interaction identities needed for those participations
- **Post-Condition:** the interaction ends in `Filtered` when it is filtered for privacy or irrelevance; otherwise it ends in `Enriched`

### Contact Enrichment

Contact enrichment acts on one contact from contact-local source material such as the current derived contact, Outlook contact identity, LinkedIn profile identity, Outlook contact data, LinkedIn connection data, imported contact notes, and cached public profile data. It produces the relatively stable "who this person is" view, not the evolving "what you have recently been discussing with them" view.

Because this worker depends on contact-local source material rather than on enriched interactions, it can be scheduled independently of interaction enrichment. The main exclusion is interaction-only unresolved identities that do not yet have a canonical contact with source-backed profile material to enrich.

This split probably wants a matching data-model boundary. The stable source-backed summary and the interaction-derived summary should be separate fields or separately owned outputs, then composed at read time into the full user-facing contact summary. That lets source-profile enrichment rerun without constantly rewriting relationship-history text, and lets interaction rollup rerun without thrashing the stable profile description.

- **Worker:** `ContactEnrichmentWorker`
- **Scope:** one derived contact with source-backed profile material
- **Criteria / Eligibility:** `Contact.NeedsEnrichment = 1`
- **Input:** `contactId`
- **Loaded Context:** the tracked contact aggregate and contact-level identities, raw Outlook contact data when available, raw LinkedIn connection data when available, and cached or live public LinkedIn profile data; source-backed lookup keys are resolved from attached identities such as `OutlookContactId` and `LinkedInProfileUrl`
- **Work:** resolve source-backed material from the contact's attached identities, ask the contact-enrichment processor for a stable profile summary plus topic list when that source material exists, and let the derived contact plus cached profile data carry the result when raw rows are absent; this worker does not decide interaction-rollup eligibility
- **Output:** updated `Contact.Summary`, replaced generated `ContactAttribute` topic rows from `ContactEnrichment`, and updated `Contact.NeedsEnrichment`
- **Post-Condition:** after a successful enrichment or reviewed skip, `Contact.NeedsEnrichment = 0`; `Contact.LastRollupUtc` is unchanged by this worker

### Contact Deduplication

Contact deduplication decides whether one unresolved identity should be attached to an existing contact, promoted into a new contact, deleted, or left for later. It owns identity resolution, not profile enrichment or relationship rollup, and should stay separate from both contact enrichment and contact rollup.

Global scheduling can still overlap with other workers, but for any specific unresolved identity the deduplication boundary should settle before interaction-derived rollup writes contact-owned relationship output. Rolling interaction evidence up onto contacts before identity assignment would force later re-enrichment and rollup repairs that should really happen once on the final owning contact.

- **Worker:** `ContactDeduplicationWorker`
- **Scope:** one unresolved identity; the agent can investigate possible matches through SQL tool calls
- **Criteria / Eligibility:** `ContactIdentity.ContactId IS NULL`; any identity with one or more attached interactions where `Interaction.NeedsEnrichment = 1` is skipped for now and stays eligible for a later rerun so the agent can see the full interaction picture once draft interactions have been enriched
- **Input:** `identityId`
- **Loaded Context:** the unresolved identity and its visible enriched interactions, plus a constrained schema surface for SQL investigation
- **Work:** ask the deduplication processor whether to attach, promote, or delete, with the processor discovering possible target contacts via `execute_sql`; then either set `ContactIdentity.ContactId`, create a new contact and attach the identity to it, or remove the unresolved identity. Protected identity types can still reject invalid delete decisions and fail the work item for later review.
- **Output:** updated `ContactIdentity.ContactId`, optionally a newly created `Contact`, and downstream `Contact.NeedsEnrichment` / `Contact.LastRollupUtc` markers on any surviving owning contact
- **Post-Condition:** attach sets `ContactIdentity.ContactId` to the chosen target contact id and sets `Contact.NeedsEnrichment = 1` without changing `Contact.LastRollupUtc`; promote creates a new contact with `NeedsEnrichment = 1` and the default `LastRollupUtc = NULL`; delete removes the unresolved identity row

### Contact Attribution

Contact attribution infers one likely first calendar-event interaction for LinkedIn contacts when deterministic guardrails establish that a first-meeting attribution is worth attempting. This worker should run after contact enrichment, because enriched profile context makes it easier to judge which nearby event is the most plausible matching interaction.

- **Worker:** `ContactAttributionWorker`
- **Scope:** one canonical contact with a LinkedIn identity and no earlier source-created identity
- **Criteria / Eligibility:** the contact passes deterministic guardrails: has a LinkedIn identity, no earlier source-created identity (like an Outlook contact), and has at least one candidate calendar event within the 7-day window ending on the LinkedIn connection date; the contact must not already have an earlier linked interaction
- **Input:** `contactId`
- **Loaded Context:** the contact's name, title, company, and summary; candidate calendar events in the 7-day attribution window; existing participations and contact context
- **Work:** the worker enforces the cheap deterministic guardrails first — no earlier identities, no already-linked earlier interaction, no existing interaction in the attribution window, and at least one visible candidate event. Only then does it call the `contact-attribution` agent to make the fuzzy choice among those candidates. The agent can use `execute_sql` to query more event detail if needed, but it should query `InteractionForQuery` so hidden events stay out of scope.
- **Output:** optionally, one new `Participation` row linking the contact identity to the inferred first event, along with source provenance indicating the attribution confidence and reasoning
- **Post-Condition:** if the agent returns a high-confidence result, a new participation is recorded; otherwise, no change is made and the contact remains eligible for re-evaluation if new evidence arrives

### Contact Rollup

Contact rollup is the interaction-derived contact worker. It runs after interaction enrichment has produced interaction-local summaries, notes, attributes, and participations, after deduplication has established which contact should own the result, and after attribution has inferred any likely first-meeting events. It updates the evolving relationship view of one canonical contact from the enriched interaction history.

This is where interaction propagation belongs. A contact can accumulate durable facts, recent-topic signals, relationship cues, and user-facing summary text from the interactions linked to that contact. That result should stay separate from source-profile enrichment so the system can preserve a stable "who this person is" summary alongside a dynamic "what your relationship with them currently looks like" summary.

**Scheduling note:** Contact attribution and contact rollup should run in the same refinement area, immediately one after the other for a given contact. Attribution should run first, then rollup should use the updated interaction graph, including any inferred first-meeting participation, when it updates relationship strength, history, and rollup-owned notes or attributes.

They intentionally share one orchestration pass but remain different workers. Attribution is graph mutation: it may create one inferred `Participation`. Rollup is graph interpretation: it reads the now-visible interaction graph and writes contact-level relationship state. Keeping them separate preserves single-responsibility workers while still guaranteeing the right batch order.

Incremental reruns matter here. The worker should be able to see the current interaction-derived summary, notes, and attributes as prior state, plus the newly relevant interactions, and decide that no material change is needed. That is the cleanest way to avoid rewriting the contact story every time an email thread gets one more message.

- **Worker:** `ContactRollupWorker`
- **Scope:** one canonical contact plus the enriched interactions that currently belong to that contact
- **Criteria / Eligibility:** a contact has at least one visible interaction where `Interaction.LastUpdatedUtc > Contact.LastRollupUtc`; with `LastRollupUtc IS NULL`, any visible interaction qualifies
- **Input:** `contactId`
- **Loaded Context:** tracked contact aggregate (including existing rollup-owned notes and attributes), all linked visible interactions, grouped interaction attributes with occurrence counts, and per-interaction summaries + notes
- **Work:** skip when linked interactions still need enrichment; otherwise call the `contact-rollup` processor with current rollup state plus interaction-derived evidence, parse patch output, apply top-level changes (`History`, `Relationship`, `RelationshipStrength`) and add-only deduped `ContactRollup` attributes/notes
- **Output:** updated `Contact.History`, `Contact.Relationship`, `Contact.RelationshipStrength`, added rollup-owned `ContactAttribute` rows, added rollup-owned `ContactNote` rows, and updated `Contact.LastRollupUtc`
- **Post-Condition:** `Contact.LastRollupUtc` is set to the worker run start UTC after successful persistence so unchanged snapshots are no longer eligible

## Query Stage

During this stage, the resulting graph is read from `derived.db`. Query consumes the graph and is not part of the mutation pipeline.
