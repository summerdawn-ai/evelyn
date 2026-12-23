# Pipeline

This document describes the Evelyn data ingest and refinement pipeline.

For the LLM agents used by the pipeline, see [AGENTS.md](AGENTS.md). For the date model and schema definitions of the databases used by the pipeline, see [DATAMODEL.md](DATAMODEL.md).

## Overview

Evelyn uses a pipeline architecture to ingest, transform, and refine data from various sources into structured data that can be consumed by interactive agents. The pipeline separates scheduling, stage coordination, work execution, and transformation:

- **Orchestrator:** selects configured sources and ordered stage operations; it can repeat the selected cycle but does not process individual work items.
- **Services:** expose stage-level operations, dispatch to workers, and coordinate eligible work. A service may run independent workers concurrently within its stage.
- **Workers:** own stage-specific work and persistence. Import workers handle resource runs, conversion workers handle resource batches, and refinement workers handle eligible items.
- **Processors:** transform source data or make decisions for a worker; they do not schedule batches or own stage ordering. Agent-assisted reasoning belongs here when semantic judgment is needed.

Source versions, enrichment flags, and completion timestamps determine which work items need attention on a subsequent pass, so repeating a cycle does not require reprocessing every item.

## Pipeline Stages

The pipeline consists of four stages:

- **Import:** During this stage, source exports are written into `raw.db` without mutating the derived graph. This stage is deterministic.
- **Conversion:** During this stage, raw source rows are projected into deterministic working entities in `derived.db`. This stage is deterministic.
- **Refinement:** During this stage, derived entities are updated in place by independent workers: interaction enrichment, contact deduplication, contact enrichment, contact attribution, and contact rollup. Interaction enrichment, contact deduplication, contact enrichment, contact attribution, and contact rollup are agentic where semantic judgment is needed, while deterministic guardrails still decide worker eligibility and hard safety checks.
- **Cleanup:** After refinement, Evelyn removes raw payloads that are no longer needed, preserving derived data and source references.

### Orchestration

A combined `evelyn run` cycle runs serially: selected imports, corresponding conversions, refinement in dependency order, then normal cleanup. Standalone `import` stops after conversion; `refine` and `cleanup` run only their respective stages. This order ensures conversion sees completed imports, refinement sees the converted graph, and cleanup can delete data that is no longer needed.

Stages and workers are designed to be able to run concurrently, but the orchestrator runs stage operations one at a time for readable logs and predictable dependencies. Parallelizing them offers little benefit: refinement services already process independent work items concurrently (up to a configured concurrency limit), and their agent calls share a limited provider resource. Refinement and individual source imports can still run in separate processes against the same database files when needed.

An interval repeats the complete selected cycle after it finishes. An incomplete import or a failed conversion or cleanup stops the cycle. Individual refinement worker errors are reported by their services without preventing later refinement passes.

### Run History

Each stage records its own activity in `Run` in the database it writes: `Import` and `Cleanup` in `raw.db`, `Convert` and `Refine` in `derived.db`. `Type` identifies the source table or refinement processor. Conversion, refinement, and cleanup write terminal outcomes with the actual start and finish times and stage counts, including zero-change passes. Conversion records success only after its last derived save. A refinement pass with item errors records `Partial`; failed items remain eligible for retry.

See [Run Pruning](DATAMODEL.md#run-pruning) for which runs Evelyn keeps and why.

## Import Stage

During this stage, source data is fetched from Microsoft Graph and LinkedIn and written into `raw.db`. The derived graph is not touched. Import is deterministic — the same source pages written twice produce the same raw rows — and runs are safe to repeat or resume over overlapping windows.

### Import Modes

Every import worker exposes distinct full, incremental, and resume operations:

- **Full** — starts a new import from the beginning of the provider resource.
- **Incremental** — uses the maximum imported source timestamp from the latest completed import as its baseline; when no completed run exists, starts a full import.
- **Resume** — continues an existing `Running` or `Faulted` run from its saved request and last persisted cursor.

### Run State

A fresh import atomically marks all `Running` imports for the same source table as `Interrupted` and creates a new `Running` import in `raw.db`. An interrupted worker cannot commit another page or change its run state.

Each page's writes and its provider-specific checkpoint in `DetailsJson` commit together. If a page fails, the run becomes `Faulted` with optional `LastErrorResponseJson` for diagnosis. Resume starts from the last committed checkpoint on that same row, so it cannot skip uncommitted data. Resume and incremental lookups consider only imports for the requested source table.

### Raw Table Upserts

Import upserts source rows and sets `RunReference` to `RunId=<guid>` for the writing import. Replaying a page after a failure or interruption updates existing snapshots (or recreates payloads removed by cleanup) rather than creating duplicates. Conversion compares `SourceReference` and `SourceVersion` before rewriting the derived graph, so replaying an unchanged page does not cause unnecessary derived updates.

### Microsoft Import

The Microsoft import worker streams Microsoft Graph pages one at a time and persists each page as a single atomic operation paired with its checkpoint update.

**Filter note**: Contacts and email combine a caller-supplied filter with the incremental baseline filtering on `lastModifiedDateTime`. Calendar filters use the case-sensitive camel-case event timestamp names `startAtUtc` and `endAtUtc`, accepting only `startAtUtc gt <timestamp>` and `endAtUtc lt <timestamp>` predicates joined by `and`; OData operators and keywords are case-insensitive. Any other filter syntax is rejected. An omitted `endAtUtc` defaults to end-of-day UTC on the day the run starts; an omitted `startAtUtc` defaults to 7,300 days before the resolved end. Incremental runs intersect that window with the 30-day overlap from their persisted baseline and reject a window with no overlap.

The moving window can reveal an old event for the first time even when its `lastModifiedDateTime` predates the incremental baseline, so incremental calendar imports retain all returned events and do not filter by `lastModifiedDateTime`, but conversion's change-key comparison skips unchanged derived interactions.

- **Worker:** `MicrosoftImportWorker`
- **Scope:** all pages for one Microsoft Graph resource (`Contacts`, `Email`, or `Calendar`)
- **Input:** resource and optional OData filter/select for full or incremental imports; resume accepts only the resource and optional run identifier, restoring the saved request
- **Client:** `MicrosoftGraphPageClient` — streams continuation-token-paged Graph responses; `MicrosoftGraphAuthenticationHandler` injects the OAuth bearer token for each request
- **Repository:** `IEvelynRawRepositoryForImport` — owns run lifecycle and transactional page writes to the raw tables
- **Work:** initialize or restore a `Run` row; for each page, parse the JSON response, begin a raw database transaction, call `ImportMicrosoftPageAsync`, persist the updated checkpoint on the run row, and commit; on a page-write failure, roll back before persisting the faulted state; clear the continuation token and mark the run `Completed` when all pages are consumed
- **Output:** upserted rows in `MicrosoftContact`, `MicrosoftEmail`, or `MicrosoftEvent` in `raw.db`, each tagged with the owning run reference; a final `Run` row in state `Completed` or `Faulted`
- **Post-Condition:** a `Completed` run's cursor is `null`; a `Faulted` run retains the last successful checkpoint so it can be resumed

### LinkedIn Import

The LinkedIn import worker follows the same page-at-a-time checkpoint pattern but uses an integer offset cursor. The LinkedIn Member Data Portability API imposes several non-standard behaviors:

- **End-of-data is signaled by an error response** (HTTP 404 or HTTP 400 with `no data found`), not by a missing next-link. `LinkedInDmaPageClient` normalizes these into a terminal page result.
- **`paging.count` and `paging.total` are unreliable.** The client counts items by examining the actual response payload.
- **No server-side timestamp filtering or ordering guarantee.** The API does not accept a date filter, and page order cannot safely identify a time boundary. Full and incremental runs therefore download every page from the first cursor and filter individual records locally when a baseline is available.

**Filter note:** Full and incremental imports accept an optional client-side filter using the case-sensitive property names `connectedOn` for connections or `sentAtUtc` for inbox messages. Connection filter values are `yyyy-MM-dd` dates; inbox filter values are ISO 8601 timestamps with a timezone, normalized to UTC. Inbox timestamps have second precision. Incremental imports include the baseline second so a distinct message with the same timestamp can still arrive. This can replay the last message after cleanup. Since connections provide only a `Connected On` date, imports retain the entire baseline date; same-day repeats are handled by idempotent raw upserts. The incremental baseline and supplied filter are persisted and restored when resuming, so remaining pages use the original criteria.

- **Worker:** `LinkedInImportWorker`
- **Scope:** all pages for one LinkedIn DMA resource (`Connections` or `Inbox`)
- **Input:** resource and optional filter for full or incremental imports; resume accepts the resource and optional run identifier and restores the saved baseline, filter, and page cursor
- **Client:** `LinkedInDmaPageClient` — streams offset-cursor-paged DMA responses with normalized end-of-data handling; `LinkedInDmaAuthenticationHandler` injects the OAuth bearer token for each request
- **Repository:** `IEvelynRawRepositoryForImport` — same contract as the Microsoft worker
- **Work:** initialize a `Run` row or restore a resumable run's baseline, filter, and cursor; validate that the filter targets the selected resource; for each non-empty page, parse the JSON and retain snapshots meeting both the filter and the persisted incremental baseline when present; begin a transaction, call `ImportLinkedInPageAsync`, persist the checkpoint even when filtering leaves no snapshots, and commit; advance the checkpoint for an empty terminal page without writing raw rows; on failure, roll back before persisting the faulted state; clear the cursor and mark the run `Completed` when no next-page link is found
- **Output:** upserted rows in `LinkedInConnection` or `LinkedInMessage` in `raw.db`, each tagged with the owning run reference; a final `Run` row in state `Completed` or `Faulted`
- **Post-Condition:** same as Microsoft; a later full or incremental import traverses every page, so gaps or partial pages left by a faulted or resumed run can be recovered

## Conversion Stage

During this stage, raw source rows are read and projected into working entities in `derived.db`. Conversion is deterministic — no LLM involvement — and is run individually for each source and resource type.

Conversion owns deterministic fields, source-backed identities, deterministic participations, and imported notes. The workers below each operate on one source-shaped work item and preserve refinement-owned output when they update an existing derived row.

### Initial Load and Incremental Update

Initial load and incremental update use the same workers but different orchestration. Initial load is broad and batch-shaped. Incremental update is narrow and only schedules work for changed or newly relevant data. That makes idempotence important: replaying the same source basis should not create duplicate rows, duplicate notes, or duplicate attributes, and reruns should only rewrite conversion-owned state when the incoming source basis for that worker actually differs. A worker should usually be allowed to see its current output as prior state so a small upstream change does not churn user-visible text when the underlying meaning has not materially changed.

When conversion updates an existing row, it rewrites the deterministic source-backed shape: source-owned identities, imported notes, deterministic participations, deterministic event notes or attributes, titles, descriptions, timestamps, provenance fields, `SourceReference`, `SourceVersion`, and the relevant `NeedsEnrichment` marker. What it does not do is overwrite the later-stage LLM output that belongs to refinement. Contact updates leave relationship state and rollup text alone, including `Summary`, `History`, `Relationship`, `RelationshipStrength`, and `LastRollupUtc`. Interaction updates leave refinement-owned `Summary` and filtering decisions alone, including `IsConfidential` and `IsIrrelevant`, while only refreshing the deterministic fields around them. LinkedIn-connection updates likewise do not claim ownership of `ContactIdentity.ContactId`; attaching identities to contacts remains a deduplication responsibility rather than a conversion responsibility.

### Microsoft Contact Conversion

Contact conversion acts on one raw Microsoft contact at a time. It seeds the display name, given name, family name, primary company, and primary title when creating a contact for a newly imported identity, but leaves them alone during updates.

- **Worker:** `MicrosoftContactConversionWorker`
- **Scope:** one raw Microsoft contact row
- **Criteria / Eligibility:** every raw Microsoft contact row is considered during a conversion run
- **Input:** the worker's raw-contact batch from `IEvelynRawRepository`
- **Loaded Context:** current source-backed contacts plus Microsoft-owned identities and notes used to find existing rows by `SourceReference` or durable Microsoft contact identity
- **Work:** create or upsert one source-backed `Contact`, one `MicrosoftContactId` identity, zero or more Microsoft-owned email identities, and an imported Microsoft note; update an existing row only when Microsoft supplies a nonblank `ChangeKey` that differs from the stored version; after each create or update, absorb any matching interaction-participant identities for newly introduced Microsoft email addresses, including deleting a promoted non-Microsoft contact when that identity had already been resolved there
- **Output:** initial profile fields for new contacts, Microsoft-owned identities, imported Microsoft note rows, and any future Microsoft-owned deterministic attributes
- **Post-Condition:** refinement-owned prose and relationship state (`Summary`, `History`, `Relationship`, `RelationshipStrength`, `LastRollupUtc`) are preserved, and `Contact.NeedsEnrichment = 1` whenever deterministic contact output changes

### Conversation Windows

Email and LinkedIn conversion group messages by conversation ID. A gap of **more than seven days** between consecutive messages starts a new interaction. Exactly seven days still extends the earlier window. The gap is measured between message timestamps, regardless of when the messages arrive.

A new batch can extend one earlier window. It stops before the next stored window, so two existing interactions never merge. Import can replay messages, for example after a metadata change. If the resulting bounds are unchanged, conversion skips the window and leaves its enrichment flag alone. This also applies to a late message entirely inside an existing window.

An extension preserves the saved summary, topics, and earlier participants and queues the interaction for enrichment. Cleanup may have removed earlier messages, so a reply need not contain the whole participant list. The stored bounds describe the interaction but cannot establish which messages the previous enrichment saw.

### Microsoft Email Conversation Conversion

Email conversation conversion acts on one split email conversation window at a time. It should run after contact conversion so Microsoft-backed identities are already available for participant resolution. It keeps the stored conversation windows valid and non-overlapping without trying to reconstruct a perfect historical source snapshot.

Interaction conversion uses `ContactManager` to reuse an existing participant identity when one already matches the current source evidence, or to create a new interaction-scoped participant identity when the person has not been seen before.

- **Worker:** `MicrosoftEmailConversionWorker`
- **Scope:** one split email conversation window
- **Criteria / Eligibility:** every split email conversation window is considered during a conversion run
- **Input:** the worker's raw email-message batch from `IEvelynRawRepository`, after `MicrosoftEmailConversationSplitter` groups it into inactivity-bounded windows
- **Loaded Context:** existing email-conversation interactions, parsed stored window bounds, and any identities needed by `ContactManager` to resolve deterministic participants
- **Work:** apply the [conversation window rules](#conversation-windows) to skip, extend or create an interaction
- **Output:** window bounds, `SourceReference`, deterministic title/description, provenance, and deterministic participations for the kept window
- **Post-Condition:** refinement-owned summaries and filtering flags stay intact, previously stored deterministic participations are kept unless the worker can replace them with a current match, and `Interaction.NeedsEnrichment = 1` whenever deterministic interaction output changes

### Microsoft Event Conversion

Event conversion acts on one raw calendar event at a time and owns the deterministic event interaction built from that source row. It should run after contact conversion so organizer and attendee resolution can reuse the identities already present in the derived graph.

- **Worker:** `MicrosoftEventConversionWorker`
- **Scope:** one raw calendar event row
- **Criteria / Eligibility:** every raw calendar event row is considered during a conversion run
- **Input:** the worker's raw calendar-event batch from `IEvelynRawRepository`
- **Loaded Context:** existing calendar-event interactions keyed by stable event source reference, plus the identities needed by `ContactManager` to resolve organizer and attendee participations
- **Work:** create or upsert one `Interaction` plus deterministic participations for organizer/attendees; update an existing row only when Microsoft supplies a nonblank `ChangeKey` that differs from the stored version
- **Output:** title, description, start/end bounds, provenance, deterministic participations, and any future deterministic event notes or attributes
- **Post-Condition:** refinement-owned summary and filtering flags are preserved, `Interaction.NeedsEnrichment = 1` is set whenever deterministic event output changes, and conversion still keeps even zero-participant events so refinement can decide relevance and privacy later with richer context

Conversion intentionally does **not** decide whether a calendar event is relevant, private, or assistant-visible. Even zero-participant events are kept so refinement can inspect richer context before filtering them out. That avoids dropping broad events such as public meetups or conferences too early, before attribution or rollup has a chance to use them.

### LinkedIn Connection Conversion

LinkedIn connection conversion acts on one raw LinkedIn connection at a time and only owns the standalone deterministic identity row for that profile.

- **Worker:** `LinkedInConnectionConversionWorker`
- **Scope:** one raw LinkedIn connection row
- **Criteria / Eligibility:** every raw LinkedIn connection row is considered during a conversion run
- **Input:** the worker's raw LinkedIn connection batch from `IEvelynRawRepository`
- **Loaded Context:** existing `LinkedInProfileUrl` identities used to find a matching deterministic identity by source reference or durable value
- **Work:** create one unresolved `LinkedInProfileUrl` identity for newly seen connections; reruns are append-only unless the worker is only backfilling missing source-tracking metadata on a legacy row
- **Output:** the standalone LinkedIn identity row itself
- **Post-Condition:** later deduplication still owns `ContactIdentity.ContactId`; conversion does not reassign identities to contacts here

### LinkedIn Conversation Conversion

LinkedIn conversation conversion follows the same incremental window policy as email conversation conversion, but uses LinkedIn inbox messages and profile-url-based participant resolution.

- **Worker:** `LinkedInConversationConversionWorker`
- **Scope:** one split LinkedIn conversation window
- **Criteria / Eligibility:** every split LinkedIn conversation window is considered during a conversion run
- **Input:** the worker's raw LinkedIn message batch from `IEvelynRawRepository`, after `LinkedInConversationSplitter` groups it into inactivity-bounded windows
- **Loaded Context:** existing LinkedIn-conversation interactions, parsed stored window bounds, and any identities needed by `ContactManager` to resolve deterministic participants from sender/recipient profile URLs
- **Work:** apply the [conversation window rules](#conversation-windows) to skip, extend or create an interaction
- **Output:** window bounds, `SourceReference`, deterministic title/description, provenance, and deterministic participations for the kept window
- **Post-Condition:** refinement-owned summaries and filtering flags stay intact, existing deterministic participations are only expanded or refreshed when conversion has current evidence, and `Interaction.NeedsEnrichment = 1` whenever deterministic interaction output changes

## Refinement Stage

During this stage, derived entities are updated in place. Refinement is not a single pass — it is a set of independent workers that each act on one eligible work item and write one coherent result. The workers are described below.

### Error Handling

#### Providers

Refinement workers use resilience policies with exponential backoff and jitter to recover from transient failures, and ignore retry-after headers so short hints cannot override backoff. In addition, pipeline worker concurrency limits can be set to help avoid throttling responses and stay within a provider's request quota. If an agent call still fails or returns an unusable result, refinement logs the failure, continues with other work items, and leaves the affected item eligible for a later refinement pass.

#### MCP Tools

Configured pipeline MCP tools are discovered when an eligible enrichment agent is first constructed. If connection or discovery fails, that work item fails and remains eligible for a later refinement pass. A missing configured tool also fails construction clearly rather than silently removing the capability.

After successful discovery, tool metadata is cached until restart. If the server later becomes unavailable and a tool invocation fails, normal SDK and Agent Framework tool-error handling applies, so the agent may produce a usable result and the worker can save it.

### Interaction Enrichment

Interaction enrichment acts on one derived interaction at a time. It reloads only the raw context needed for that interaction and produces one coherent interaction-local update. More recent interactions are considered more relevant and processed first.

Conversation and event enrichment receive the saved summary and generated topics as JSON after the source evidence. They return a complete revised summary and topic list. Conversations show timestamped excerpts from the available messages, which can overlap earlier evidence. Long threads show the first and last ten emails or eight LinkedIn messages per end, with the gap count. Calendar updates can supersede an earlier agenda. Suggested mentions are new proposals only.

- **Worker:** `InteractionEnrichmentWorker`
- **Scope:** one derived interaction
- **Criteria / Eligibility:** currently scheduled for interactions with `NeedsEnrichment = true` and an enrichable interaction type; malformed source references are skipped inside the worker
- **Input:** `interactionId`
- **Loaded Context:** the tracked interaction aggregate, existing participations and linked contacts, the parsed source reference, raw source content for that source reference, and raw participant candidates extracted from that content
- **Work:** reload raw context, filter for privacy and relevance, invoke the conversation- or event-enrichment processor for surviving interactions, resolve or create interaction-participant identities from deterministic raw participant data, add event-only agent-suggested mention participations when needed, replace generated interaction topic attributes, and write the interaction summary plus final processing state
- **Output:** updated `Interaction.Summary`, generated interaction topic attributes, added participations, and any newly created or resolved interaction identities needed for those participations
- **Post-Condition:** the interaction ends in `Filtered` when it is filtered for privacy or irrelevance; otherwise it ends in `Enriched`

### Contact Deduplication

Contact deduplication decides whether one unresolved identity should be attached to an existing contact, promoted into a new contact, deleted, or left for later. It owns identity resolution, not profile enrichment or relationship rollup, and should stay separate from both contact enrichment and contact rollup. Identities are queued alphabetically by display name and processed in parallel, since concurrent workers will very rarely promote two unresolved identities for the same person before either promotion is visible. That duplicate-promotion race is accepted to avoid serializing independent long-running agent calls.

Global scheduling can still overlap with other workers, but for any specific unresolved identity the deduplication boundary should settle before interaction-derived rollup writes contact-owned relationship output. Rolling interaction evidence up onto contacts before identity assignment would force later re-enrichment and rollup repairs that should really happen once on the final owning contact.

- **Worker:** `ContactDeduplicationWorker`
- **Scope:** one unresolved identity; the agent can investigate possible matches by querying the database
- **Criteria / Eligibility:** `ContactIdentity.ContactId IS NULL`; any identity with one or more attached interactions where `Interaction.NeedsEnrichment = 1` is skipped for now and stays eligible for a later rerun so the agent can see the full interaction picture once draft interactions have been enriched
- **Input:** `identityId`
- **Loaded Context:** the unresolved identity and its visible enriched interactions, plus a constrained schema surface for SQL investigation
- **Work:** ask the deduplication processor to query the database for possible matches and decide whether to attach, promote, skip, or delete the identity; apply the decision unless it would delete a protected identity, in which case the work item fails for later review
- **Output:** updated `ContactIdentity.ContactId`, optionally a newly created `Contact`, and downstream `Contact.NeedsEnrichment` / `Contact.LastRollupUtc` markers on any surviving owning contact
- **Post-Condition:** attach sets `ContactIdentity.ContactId` to the chosen contact ID and leaves `Contact.LastRollupUtc` unchanged; attaching a Microsoft contact ID or LinkedIn profile URL sets `Contact.NeedsEnrichment = 1`, while other attachments preserve the existing flag; promote creates a new contact with `NeedsEnrichment = 1` and the default `LastRollupUtc = NULL` and attaches the identity to it; skip leaves `ContactIdentity.ContactId = NULL` so the identity remains eligible for a later pass; delete removes the unresolved identity row

### Contact Enrichment

Contact enrichment acts on one contact from contact-local source material such as the current derived contact, Microsoft contact identity, LinkedIn profile identity, Microsoft contact data, LinkedIn connection data, imported contact notes, and any additional available contact data. It produces the relatively stable "who this person is" view, not the evolving "what you have recently been discussing with them" view. Contacts are processed alphabetically by display name.

Contact enrichment runs after deduplication so it can process newly promoted contacts and existing contacts that gained a profile identity.

Because this worker depends on contact-local source material rather than on enriched interactions, it can be scheduled independently of interaction enrichment. The main exclusion is interaction-only unresolved identities that do not yet have a canonical contact with source-backed profile material to enrich.

`Contact.Summary` is owned by this worker; `Contact.History`, `Contact.Relationship`, and `Contact.RelationshipStrength` are owned by contact rollup. The two workers write to separate fields so reruns of either leave the other's output untouched.

Both agents see all contact attributes, but each replaces only its own attributes, identified by `SourceKind`. Other attributes are read-only context. For generated attributes and profile notes, `SourceEvidence` describes the factual basis and its date when known. `SourceConfidence` is the agent's estimate of support, not a measure of freshness. Neither field is required to retain an existing fact.

Different sources can support the same fact. Each agent should record only what its own evidence supports, not copy another agent's output as corroboration.

- **Worker:** `ContactEnrichmentWorker`
- **Scope:** one derived contact with source-backed profile material
- **Criteria / Eligibility:** `Contact.NeedsEnrichment = 1`
- **Input:** `contactId`
- **Loaded Context:** the tracked contact aggregate and contact-level identities, raw Microsoft contact data when available, raw LinkedIn connection data when available, and any additional available contact data; source-backed lookup keys are resolved from attached identities such as `MicrosoftContactId` and `LinkedInProfileUrl`
- **Work:** when a raw record or LinkedIn profile URL is available, revise the saved profile using the available evidence; missing records alone do not invalidate earlier facts; the final JSON input includes canonical details, the summary and all enrichment-owned attributes and notes; notes and attributes from other sources remain separate evidence
- **Output:** updated canonical fields and `Contact.Summary`, the complete replacement set of `ContactEnrichment` attributes and notes, and updated `Contact.NeedsEnrichment`
- **Post-Condition:** after a successful enrichment or reviewed skip, `Contact.NeedsEnrichment = 0`; `Contact.LastRollupUtc` is unchanged by this worker

### Contact Attribution

Contact attribution infers one likely first calendar-event interaction for LinkedIn contacts when deterministic guardrails establish that a first-meeting attribution is worth attempting. This worker should run after contact enrichment, because enriched profile context makes it easier to judge which nearby event is the most plausible matching interaction. Contacts are processed alphabetically by display name.

Unlike most refinement selectors, attribution must react to newly arrived interaction data in several ways: it can add an inference for a new candidate event, update or replace an inference when another candidate arrives, or remove an inference when new genuine identity or participation evidence disproves it. Its orchestration therefore selects contacts from these separate incremental triggers before the worker applies the final deterministic guardrails.

- **Worker:** `ContactAttributionWorker`
- **Scope:** one canonical contact with a LinkedIn identity and no earlier source-created identity
- **Criteria / Eligibility:** a dated LinkedIn identity anchors a seven-day window ending on its connection date; a newly visible candidate calendar event in that window with `Interaction.LastUpdatedUtc` or the linked identity's `LastUpdatedUtc` newer than `Contact.LastRollupUtc` selects the contact for an initial or replacement decision when no genuine earlier identity or pre-window-end participation exists; an existing inferred `LinkedInConnection` participation is selected for cleanup when a newly updated earlier identity or genuine pre-window-end participation disproves it; with `LastRollupUtc IS NULL`, any matching candidate or disqualifying evidence qualifies; inferred `LinkedInConnection` participations are provisional rather than genuine disqualifying evidence
- **Input:** `contactId`
- **Loaded Context:** the contact's name, title, company, and summary; candidate calendar events in the 7-day attribution window; existing participations and contact context
- **Work:** the worker enforces the cheap deterministic guardrails first — no earlier identities, no genuine already-linked earlier interaction, no genuine interaction in the attribution window, and at least one visible candidate event; only then does it call the `contact-attribution` agent to make the fuzzy choice among the complete current candidate set; the agent can query the database for more event detail if needed, but it should query `InteractionForQuery` so hidden events stay out of scope
- **Output:** one optional inferred `Participation` row linking the contact identity to the chosen first event, with source provenance indicating the attribution confidence and reasoning; a later review adds an inferred row, updates or replaces an existing inferred row, or removes it after an abstention or when later genuine evidence disproves it
- **Post-Condition:** every non-error attribution outcome whose candidate snapshot remains current continues into contact rollup; an inferred participation becomes rollup evidence; an abstention or deterministic skip completes a no-evidence rollup and advances `Contact.LastRollupUtc`, so unchanged candidates do not submit the contact again; a newly imported or updated visible candidate event in the seven-day window reopens attribution; if a candidate changes during the agent review, rollup is withheld so its later watermark cannot acknowledge unseen evidence; the next batch retries attribution

### Contact Rollup

Contact rollup is the interaction-derived contact worker. It runs after interaction enrichment has produced interaction-local summaries, notes, attributes, and participations, after deduplication has established which contact should own the result, and after attribution has inferred any likely first-meeting events. It updates the evolving relationship view of one canonical contact from the enriched interaction history. Contacts are processed alphabetically by display name.

This is where interaction propagation belongs. A contact can accumulate durable facts, recent-topic signals, relationship cues, and user-facing summary text from the interactions linked to that contact. That result should stay separate from source-profile enrichment so the system can preserve a stable "who this person is" summary alongside a dynamic "what your relationship with them currently looks like" summary.

**Scheduling note:** Contact attribution and contact rollup should run in the same refinement area, immediately one after the other for a given contact. Attribution should run first, then rollup should use the updated interaction graph, including any inferred first-meeting participation, when it updates relationship strength, history, and rollup-owned attributes.

They intentionally share one orchestration pass but remain different workers. Attribution is graph mutation: it may create one inferred `Participation`. Rollup is graph interpretation: it reads the now-visible interaction graph and writes contact-level relationship state. Keeping them separate preserves single-responsibility workers while still guaranteeing the right batch order.

Incremental reruns use recent interactions to keep the relationship history current. The first eligible review in each period uses full history to check the relationship against older evidence. The interval alone never schedules a review.

- **Worker:** `ContactRollupWorker`
- **Scope:** one canonical contact plus the enriched interactions that currently belong to that contact
- **Criteria / Eligibility:** a contact has at least one visible interaction where `Interaction.LastUpdatedUtc > Contact.LastRollupUtc` or, after an initial rollup, an identity where `Identity.LastUpdatedUtc > Contact.LastRollupUtc`; with `LastRollupUtc IS NULL`, any visible interaction qualifies; a successful attribution outcome also queues the contact so no-evidence outcomes receive the same completed-review watermark
- **Input:** `contactId`
- **Loaded Context:** the tracked contact, its identities, attributes, and all linked interactions; the prompt includes the identity timeline, read-only contact attributes from other sources, visible interaction summaries, notes, participation evidence, and attribute counts, followed by the saved rollup as JSON
  - use full history for the first rollup, missing history, or up to ten visible interactions
  - use full history when `Contact.LastRollupUtc` falls in an earlier period; `Evelyn:Pipeline:FullRollupIntervalDays` sets the period length from `Contact.CreatedUtc` (default seven days, zero for full history every time)
  - otherwise use the latest ten by start time; a reply to an older conversation can wait until the next full review
  - keep the newest complete interactions and their counts within 1 MiB of UTF-8 text; mark any subset as partial
- **Work:** skip when linked interactions still need enrichment; with visible evidence, request a complete rollup that preserves unchanged facts; reject incomplete responses before saving
- **Output:** updated `Contact.History`, `Contact.Relationship`, `Contact.RelationshipStrength`, the complete set of rollup-owned `ContactAttribute` rows, and `Contact.LastRollupUtc`
- **Post-Condition:** `Contact.LastRollupUtc` is set to the worker run start UTC after successful persistence, including when there are no visible interactions, so unchanged snapshots are no longer eligible

## Cleanup Stage

During this stage, source material is removed from `raw.db` once refinement no longer needs it. After cleanup of a fully processed and refined import, the payload tables should normally be empty. Cleanup is meant to be run sequentially after refinement, but it allows for uncoordinated concurrency with import or refinement by deleting data in small batches and comparing original run references so concurrently updated rows survive.

After all selected resources succeed, database maintenance runs and compacts the raw database file if sufficient space can be reclaimed, then attempts to truncate the write-ahead log.

**Forced cleanup note:** A forced cleanup discards all selected payloads, even unconverted data and inputs for pending work. Checkpoints survive, so recovering lost inputs may require a full import.

- **Service:** `CleanupService`
- **Scope:** `MicrosoftEmail`, `MicrosoftEvent`, `MicrosoftContact`, `LinkedInMessage`, and `LinkedInConnection` independently, including disabled connectors unless restricted by `--connector Microsoft` or `--connector LinkedIn`
- **Criteria / Eligibility:** the referenced import must have completed or been interrupted strictly before the latest successful conversion of the same type started (import `UpdatedAtUtc` < conversion `CreatedAtUtc`); missing evidence, ties, and `Running` or `Faulted` imports protect their own rows; failed conversions never advance the cutoff
- **Loaded Context:** raw keys, run references and message timestamps; read-only derived history, pending interaction references and conversation windows, contact identities and enrichment state
- **Work:** retain events and messages in unfinished interactions, including both endpoints of each conversation window; an unconverted reply does not protect older messages in the same thread; retain source profiles for unresolved identities and contacts awaiting enrichment; delete other covered rows, including those conversion deliberately discarded
- **Output:** one terminal `Cleanup` entry per attempted resource, including passes that delete nothing; successful runs record the number of source records observed, actual deletions, retained records and whether cleanup was forced
- **Post-Condition:** derived data and source references remain intact; import checkpoints still support resume and incremental imports
