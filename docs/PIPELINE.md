# Data Ingestion Pipeline

This document describes the intended data ingestion pipeline from raw source data to the clean online system. For the non-deterministic (LLM-based) enrichment stages, see [ENRICHMENT.md](ENRICHMENT.md).

Raw and draft data only ever stays local. Agentic work on sensitive data is done locally and only where an LLM is needed. Clean data is the only data pushed online.

---

## Stage 1 — Ingest (Deterministic)

Pull raw data from Outlook and LinkedIn into the raw local database.

- Data at this stage is sensitive: personal relationships, medical appointments, confidential business matters.
- Users may define an arbitrary `$filter` expression to narrow what is ingested if desired.

**State after this stage:** raw data only.

---

## Stage 2 — Collate (Deterministic)

Build draft interactions and draft contacts directly from raw data without any LLM involvement.

### Draft interactions

- Group emails by conversation and timeframe into draft email conversation interactions.
- Group LinkedIn messages by topic and timeframe into draft LinkedIn conversation interactions.
- Take calendar events as-is into draft calendar event interactions.
- Add a **`linkedin_connection_created`** synthetic interaction for each LinkedIn connection, timestamped to the connection date.
- Add an **`outlook_contact_created`** synthetic interaction for each Outlook contact, timestamped to the contact creation date.
- Reference raw source data; create a participant list from senders, recipients, and attendees, but do not join with contacts yet.

### Draft contacts

- Seed all usable Outlook contacts.
- Seed all LinkedIn connections.
- Match LinkedIn connections to Outlook contacts by normalized name and other available signals.
- Prefer richer company and title data where LinkedIn has more useful values than Outlook.
- Add location information from LinkedIn and Outlook where available.
- Add contact info (email addresses, profile URLs) — not a core use case but useful for matching.
- Link each draft contact to its raw source notes.

**State after this stage:** draft contacts and draft interactions built from raw data only.

---

## Stage 3 — Enrich, Summarize & Analyze (Agentic)

Use LLM calls to extract structure from raw text, classify interactions, and produce summaries. All agentic work at this stage runs locally against sensitive data.

### Contact enrichment

Run this after interaction enrichment inside stage 3, not before it, so any new candidate contacts created while enriching interactions are available for the same stage-three pass.

- Turn raw contact notes into structured notes, topic tags, and interest signals.
- Extract **`met_at`** candidate facts (e.g. "Met at GenAI 2026") into special candidate interaction notes, analogous to candidate participants on events. These are stored as facts on the contact for query-time correlation rather than eagerly matched.
- When a contact has a LinkedIn profile identity, load the cached public profile or fetch it on demand, cache the raw `data` JSON locally, and treat it as additional source material for the contact-enrichment prompt.
- Turn raw public LinkedIn profiles into structured and enriched contact data such as location, job title, interest tags inferred from summary and employment history, and a short overall summary across employment history.

### Interaction filtering

Classify each draft interaction before enriching it:

- **Privacy filter** — based on subject alone, determine whether the interaction is private (doctor's appointment, personal relationship event). If private, mark as skipped with reason. Keep raw data but exclude from all further pipeline stages and from the clean export.
- **Email importance filter** — based on the other email address and subject, determine whether an email thread is unimportant (order confirmation, newsletter, automated notification). If unimportant, mark as skipped with reason.
- **Event importance filter** — based on event subject, participant count, and notes:
  - Skip if the event looks like a personal task or logistics item (pick up dog, blocker, dentist, reminder).
  - **Keep** if the subject suggests a social or professional occasion, even with no participants and no notes — it may be needed for query-time contact correlation.
  - Mark skipped items with reason.

### Interaction enrichment

For each non-skipped draft interaction:

- Provide the LLM with email text, attendees, subject, notes, and other available context.
- Extract and return:
  - A privacy-safe **summary**.
  - **Topic tags**.
  - A list of **participant candidates** — names and/or email addresses extracted from subject and body — as structured candidates with evidence and confidence, not final resolved identities.
- For calendar events, also extract **location-based participant candidates** where the event location string contains a person's name or address (e.g. `"at John Doe, Highway 1"` or `"Highway 1, Zurich"`). These are surfaced with `candidate_type = address` and fuzzy-matched deterministically against contacts in the Build stage, the same way name candidates are matched.

### Stage-three ordering

1. Filter and enrich interactions.
2. Create any new candidate contacts implied by those interactions.
3. Enrich contacts from Outlook notes plus optional public LinkedIn profile data.

**State after this stage:** draft contacts and draft interactions with LLM-enriched data alongside raw data; no private interactions remain untagged.

---

## Stage 4 — Build (Deterministic)

Construct the clean, non-sensitive canonical layer from the enriched drafts.

### Clean interactions

- Build a clean interaction record for each non-skipped draft interaction, keeping the same interaction ID.
- Remove all raw data and links to raw source records; retain only summary, topic tags, subject, metadata, and participant candidates.
- Resolve participant candidates and structured participants to existing contacts using deterministic matching:
  - Exact email address or LinkedIn profile URL match.
  - Exact normalized full-name match.
  - Fuzzy name match above a strict confidence threshold.
- Where no existing contact can be matched, create a new **inferred draft contact** and link it to the interaction.

### Public profile data

- For each draft contact (including newly inferred ones), fetch public profile data from LinkdAPI unless the contact is low-importance.
- Other public data enrichment based on name and company is a possible future addition but not a core use case.

### Clean contacts

- Build a clean contact record for each draft contact based on the draft data and the full interaction history.
- Calculate derived signals deterministically: topic tags, interest attributes, relationship strength score and label, category.
- An additional agentic enrichment pass per contact could be added later or triggered on demand, but the default build is deterministic given the volume of data involved.

**State after this stage:** clean contacts and clean interactions with no raw data, no private data, only metadata and derived signals.

---

## Stage 5 — Publish (Deterministic)

Push clean contacts and clean interactions to the online system for querying.

- Only clean data ever leaves the local machine.
- Raw data, draft data, and skipped interactions remain local only.
