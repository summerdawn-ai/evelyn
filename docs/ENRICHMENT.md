# Enrichment

This document describes Evelyn's current stage-three agentic enrichment pipeline. For the full stage sequence, see [PIPELINE.md](PIPELINE.md). For the table-level schema, see [DATAMODEL.md](DATAMODEL.md). For the behavior and intent of attributes and notes, see [ATTRIBUTES.md](ATTRIBUTES.md).

## Overview

Enrichment runs after deterministic conversion has already created derived contacts, interactions, and participations in `derived.db`.

The stage has two passes:

1. interaction filtering and interaction enrichment
2. contact enrichment

The current implementation is worker-based:

- `EnrichService` queries only enrichable interaction/contact IDs from `derived.db`
- each interaction/contact is processed in its own DI scope
- the worker loads the tracked derived entity it needs
- interaction workers reload only the raw source rows needed for that interaction via `SourceReference`
- contact workers reload only the raw Outlook/LinkedIn rows needed for that contact
- summaries, attributes, flags, and new participations are written back into `derived.db`
- optional public LinkedIn profile data is read through the shared cache in `shared.db`

The raw database used for those reloads comes from the configured DI graph. Stage-three workers do not accept a per-run raw-database path override.

## Enrich Namespace Flow

```mermaid
flowchart TD
    PES[EnrichService]
    IW[InteractionEnrichmentWorker]
    CW[ContactEnrichmentWorker]
    IRCL[IInteractionRawContentLoader]
    IRC[InteractionRawContent]
    IPB[InteractionPromptBuilder]
    IF[InteractionFilter]
    IE[InteractionEnricher]
    CPB[ContactPromptBuilder]
    CE[ContactEnricher]
    CM[ContactManager]

    PES --> IW
    PES --> CW

    IW --> IRCL
    IRCL --> IRC
    IW --> IF
    IW --> IE
    IW --> CM
    IW --> IRC

    IF --> IPB
    IE --> IPB

    CW --> CE
    CE --> CPB
```

## Interaction Enrichment

### Execution Order

`EnrichService` selects interactions with `NeedsEnrichment = true` whose `Type` is actually enrichable (`EmailConversation`, `LinkedInConversation`, `CalendarEvent`) and runs them through `InteractionEnrichmentWorker`.

For each interaction the worker:

1. loads the tracked derived interaction plus linked participations/contacts
2. parses `SourceReference`
3. reloads the matching raw email messages, LinkedIn messages, or calendar event rows through `IInteractionRawContentLoader`
4. runs filtering from the derived interaction context plus the loaded raw content
5. either marks the interaction filtered or runs the full enrichment prompt
6. resolves deterministic and suggested participations
7. writes the result back to `derived.db`

The worker owns all database loading. `InteractionFilter` and `InteractionEnricher` build their own prompts internally from the loaded derived context and raw content, and the prompt builders do not load from storage.

The loaded `InteractionRawContent` also owns raw participant extraction. It exposes normalized participant candidates directly, so prompt builders no longer parse raw participant rows themselves.

### Filtering Prompt

The filter step is intentionally compact. It includes only the pieces needed to decide privacy or irrelevance, such as:

- interaction type
- date range
- title and deterministic description when available
- participant names and participant count
- a summarized subject/title
- a short preview of the underlying source material

If the filter says an interaction is private or irrelevant, the interaction is updated in place, its confidentiality or irrelevance flags are set, and its enrichment need is cleared.

### Full Enrichment Prompt

For non-filtered interactions, the full prompt adds richer source-specific evidence.

Shared prompt fields:

- interaction type
- participant display names
- primary counterpart when there is a single clear other person
- date range
- existing deterministic description
- first-name preference instruction
- direction metadata when it can be inferred

Source-specific evidence:

| Interaction Type | Evidence Included |
|---|---|
| Email conversation | Bounded head-and-tail message selection, subject summary, sender display names, per-message previews capped at 255 characters |
| LinkedIn conversation | Bounded head-and-tail message selection, conversation title or subject, sender display names, per-message content capped at 300 characters |
| Calendar event | Organizer, inferred user role, location, attendees, title, and a trimmed notes/body preview |

Message selection is deliberately bounded so prompts keep the opening and closing context without sending entire threads.

- Email keeps up to 10 messages from the start and 10 from the end of the conversation window.
- LinkedIn keeps up to 8 messages from the start and 8 from the end.

### Model Output

The interaction-enrichment agent returns JSON with:

- `summary`
- `topics`
- `suggested_contacts`

`summary` is a recognizable privacy-safe description.
`topics` are reusable tags stored as `InteractionAttribute` rows.
`suggested_contacts` are likely real people mentioned in the interaction body or subject.

### Privacy and Naming Rules

The interaction-enrichment system prompt enforces:

- first names only in normal summaries
- surnames only when needed to disambiguate two people with the same first name in one interaction
- no email addresses, phone numbers, URLs, order numbers, or other technical identifiers in summaries or topics
- deliberately vague summaries for sensitive personal, legal, financial, health, or family matters
- no invented detail

### Participation Updates

Interaction enrichment can add graph links in two ways:

1. deterministic participations recovered directly from raw participants and attendees
2. suggested participations inferred from `suggested_contacts`

Both are persisted as `Participation` rows so provenance stays explicit on the link itself.

### Writes

For surviving interactions, enrichment persists:

- `Interaction.Summary`
- topic attributes
- new participations
- `NeedsEnrichment = false`
- `NeedsRollup = true` on linked contacts

## Contact Enrichment

After the interaction pass, `EnrichService` runs a separate contact-enrichment pass over contacts with `NeedsEnrichment = true`.

### Input Bundle

`ContactEnrichmentWorker` builds one prompt from up to four sources:

1. the current derived contact and its identities
2. the matching raw Outlook contact
3. the matching raw LinkedIn connection
4. the cached public LinkedIn profile, when available

`ContactPromptBuilder` formats those sources into labeled sections so the agent can distinguish imported source data from already-derived contact fields.

### Output

The contact-enrichment agent returns JSON with:

- `summary`
- `topics`

These results are written back to the contact and its attribute rows in `derived.db`.

Contacts with no useful source material, or with empty agent output, still clear `NeedsEnrichment` so the queue reflects completed review.

### LinkedIn Public Profile Cache

Public LinkedIn profiles are not stored in `raw.db` or in the main derived graph tables. They live in `shared.db` behind the cache-backed `ILinkedInProfileClient`.

Current runtime behavior:

- the cache is always consulted first
- the default DI setup does not register the live HTTP provider unless configured
- therefore enrichment is cache-first and may be cache-only depending on app wiring

That keeps stage-three contact enrichment working with already-cached profile data without requiring a live third-party account.
