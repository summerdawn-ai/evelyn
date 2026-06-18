# WIP

This document holds working architecture notes behind [`PIPELINE.md`](PIPELINE.md). It is temporary and should later be reduced into durable notes or deleted.

## Terminology

The terms should stay distinct. An orchestrator decides what work to schedule. A worker performs one scoped unit of work. An agent is only the LLM-facing part inside a worker. That split matches the runtime boundaries we actually need.

## Document Status

The main target-state documents are now [`PIPELINE.md`](PIPELINE.md) and [`AGENTS.md`](AGENTS.md).

## Why The Stage Model Breaks Down

The old stage model is still fine as a coarse explanation of data flow, but it becomes misleading once the system supports overlapping imports, replayed source windows, concurrent background work, and partial reenrichment. At that point the real question is not "what is stage three doing?" but "which rows are eligible for which workers right now?"

## Source Reference And Change Detection

The strongest idea in the current design discussion is to treat source reference as versioned provenance, not only as identity. A worker should be able to tell whether a derived row still reflects the same source basis it was built from.

For events and contacts, that likely means including a source-side last-modified value or equivalent version marker. For grouped units such as email conversations, it likely means encoding the identity of the group together with the time range or other bounded shape that defines the converted interaction. The key point is not the exact string format; the key point is that conversion can cheaply answer "same source basis or changed source basis?"

## Worker Scope

Import should act on batches or files. Conversion should act on one source-scoped unit at a time, such as one Outlook contact, one LinkedIn connection, one calendar event, or one email conversation window. Interaction enrichment should act on one interaction. Contact enrichment, contact deduplication, and contact rollup should each act on one contact-shaped work item with clearly separated write ownership.

This feels like the right boundary because each worker then owns one coherent write and can be retried independently. It also keeps concurrent execution reasonable because workers mostly write to different rows.

We also want to be able to trigger each individual stage, and possibly each individual worker, from the dev harness. That pushes the code toward smaller orchestration surfaces instead of one broad enrichment entry point. In practice it means the current `RefinementService` shape should split into separate orchestration entry points such as interaction enrichment and contact enrichment, each of which can then expose narrower worker execution beneath it.

## Namespace Shape

The core code should not be grouped primarily by stage. It makes more sense to group by runtime role: agents, workers, orchestration, clients, and similar boundaries. A service such as `RefinementService`, or a later `InteractionEnrichmentService`, is orchestration. `InteractionEnrichmentWorker` and the contact-facing workers belong under workers. That structure matches the architecture more honestly than a stage-based namespace split.

## Contact Enrichment Versus Contact Rollup

Keeping interaction enrichment and contact enrichment separate is still the right move, but "contact refresh" is too coarse. There are really two different contact-facing workers. One worker enriches the contact from contact-local source material such as Outlook or LinkedIn profile data. Another worker rolls enriched interaction evidence back up onto the canonical contact after deduplication.

That avoids a common failure mode where interaction processing slowly turns into a hidden contact projection system. It also makes the prompt design cleaner because the source-profile worker and the interaction-rollup worker have different jobs, different freshness rules, and different reasons to rerun.

The most promising shape is to split the contact summary itself into two owned outputs: a stable source-backed summary that says who the person is, and a dynamic interaction-derived summary that says what your relationship with them currently looks like. Query can compose those into the user-facing summary instead of forcing one worker to keep rewriting the other's text.

## Contact Deduplication

Contact deduplication should be its own actor. Folding it into convert or either contact-facing enrichment worker would make those stages harder to reason about, especially once there are multiple possible source records for the same person and once contact enrichment and contact rollup start to write richer summaries and attributes.

The current implementation direction is to keep deterministic guardrails focused on worker eligibility and hard safety checks, then let an agent decide attach versus promote versus delete for unresolved identities. The key guardrail today is: skip any identity that still has unenriched interactions, then send identity evidence plus whatever visible interactions remain to the agent and let it investigate possible matches directly through SQL tool calls over a constrained schema surface. Protected identity types can still reject invalid delete decisions and fail the work item for a later rerun.

## Initial Load

The initial load case is different enough to deserve its own orchestration strategy. The same workers can still be reused, but the scheduler can be much more aggressive and may benefit from a temporary in-memory representation before writing the resulting graph back to SQLite.

That idea makes sense for throughput, but it should stay an optimization on top of the same worker contracts rather than a separate data model.

## State Model

The codebase has now moved away from one overloaded shared state enum. The more useful split is between lifecycle facts on the row and worker-eligibility flags. A row can be valid and queryable while still be eligible for a later worker.

I think your direction here is right: do not force everything into one linear progression. Use local state where state is real, and use freshness markers or eligibility markers where the real problem is "should this worker run again?"

## What I Think About The Overall Direction

I think the architecture direction is strong. The orchestrator/worker split is a better mental model than the current stage model, especially for incremental updates. Separating contact refresh from interaction enrichment is also the right boundary. The source-reference idea is particularly important because it gives conversion and reenrichment a concrete way to decide whether work is stale.

The main caution is to keep the actor set small and crisp. If every nuance becomes a new actor, the system will become hard to follow. My bias would be to start with import, convert, interaction enrichment, contact refresh, and contact deduplication as the core set, then only split further when one of those workers becomes too broad.
