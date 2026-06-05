# Enrichment

This document describes Evelyn's current stage-three agentic enrichment pipeline. For the full stage sequence, see [PIPELINE.md](PIPELINE.md).

## Overview

Enrichment runs after deterministic conversion has already created derived contacts, interactions, and participations in `derived.db`.

The stage has two passes:

1. interaction filtering and interaction enrichment
2. contact enrichment

Both passes read detailed source context from the raw snapshot owned by `IEvelynRawRepository`. The stage writes summaries, attributes, flags, and new participations back into `derived.db`. Optional public LinkedIn profile data is read through the shared cache in `shared.db`.

---

## Interaction Enrichment

### Execution Order

`EnrichService` loads interactions in `DerivedProcessingStates.Collated` and processes them one at a time.

For each interaction it:

1. parses the stored `SourceReference`
2. reloads the matching raw email messages, LinkedIn messages, or calendar event rows from the snapshot
3. runs the filter prompt
4. either marks the interaction filtered or runs the full enrichment prompt
5. writes the result back to `derived.db`

### Filtering Prompt

The filter step is intentionally compact. It includes only the pieces needed to decide privacy or irrelevance, such as:

- interaction type
- date range
- title and deterministic description when available
- participant names and participant count
- a summarized subject/title
- a short preview of the underlying source material

If the filter says an interaction is private or irrelevant, the interaction is updated in place via `UpdateInteractionFilterAsync` and marked `Filtered`.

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

| Interaction type | Evidence included |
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

### Privacy And Naming Rules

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
- `DerivedProcessingStates.Enriched`

---

## Contact Enrichment

After the interaction pass, `EnrichService` runs a separate contact-enrichment pass.

### Input Bundle

`ContactPromptBuilder` builds one prompt from up to four sources:

1. the current derived contact and its identities
2. the matching raw Outlook contact
3. the matching raw LinkedIn connection
4. the cached public LinkedIn profile, when available

The contact prompt includes structured sections for each source so the agent can distinguish imported source data from already-derived contact fields.

### Output

The contact-enrichment agent returns JSON with:

- `summary`
- `topics`

These results are written back to the contact and its attribute rows in `derived.db`.

### LinkedIn Public Profile Cache

Public LinkedIn profiles are not stored in `raw.db` or in the main derived graph tables. They live in `shared.db` behind `IEvelynSharedRepository`.

Current runtime behavior:

- the cache is always consulted first
- the default DI setup does not register the live LinkdAPI HTTP client
- therefore enrichment is currently cache-only unless the app wiring is changed later

That keeps stage-three contact enrichment working with already-cached profile data without requiring a live third-party account.

---

## Current Limitations

- Interaction enrichment is currently serialized through one loop in `EnrichService`.
- Cleanup/finalization of provisional contacts is still a later stage.
- Query relies on the in-place derived graph rather than on a separately finalized export.

Those are workflow limitations, not schema mismatches: the active code path is already raw -> derived + shared, with enrichment writing back into the derived graph in place.
