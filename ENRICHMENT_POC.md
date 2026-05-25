# Enrichment POC

Working notes for the separate enrichment database that sits alongside the raw ingest database.

## Goal

Build a second SQLite database that contains:

- **contacts** as the canonical enriched people layer
- **interactions** as the canonical history layer

The raw Outlook / LinkedIn / calendar / email exports stay in the existing ingest database. The enrichment database is intentionally separate so the proof-of-concept can iterate quickly without coupling to the raw schema.

## Raw data snapshot

Observed in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.db`:

- `contacts`: 693 Outlook contacts
- `linkedin_connections`: 228 LinkedIn connections
- `email_messages`: 23,537 emails across 17,224 conversations
- `email_participants`: 79,312 participant rows
- `calendar_events`: 4,031 events
- `calendar_attendees`: 455 attendee rows across 220 events
- `linkedin_messages`: 3,418 messages across 735 conversations

Early matching observations:

- Outlook contact display names are unique, which makes exact normalized-name matching practical.
- A first normalized full-name pass maps **54 / 228** LinkedIn connections onto existing Outlook contacts with no ambiguous matches.
- Only **141 / 693** Outlook contacts currently have email addresses, so email-to-contact matching cannot rely on address alone.
- Calendar attendee coverage is sparse, so attendee matching needs a subject-based fallback for cases like `Coffee with Marco Arnold` or `Bjorn + Nathan`.

## Enriched database path

Current POC target:

- `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.enriched.db`

## Minimal schema

### `contacts`

Canonical enriched people records with only lightweight identifying and queryable fields:

- display name / given name / family name
- primary company / title
- category
- connection strength score + label
- optional location / summary
- analysis notes

### `contact_identities`

External identifiers attached to a contact. This is how the enriched graph links back to raw sources without direct cross-database joins.

Current identity types:

- `outlook_contact_id`
- `linkedin_profile_url`
- `email_address`

### `contact_attributes`

Generic facts and transient signals about a contact.

Current attribute types:

- `interest`
- `tag`

Current attribute statuses:

- `stable`
- `transient`

### `interactions`

Canonical history records with provenance-heavy fields:

- interaction type
- title / summary
- time range
- location
- source system
- source entity type
- source entity id
- confidence
- analysis notes

Current interaction types:

- `email_conversation`
- `linkedin_conversation`
- `calendar_event`

### `interaction_contacts`

Many-to-many link between contacts and interactions, with role / confidence / evidence.

### `source_processing`

Tracks what the enrichment run did with each source item so reruns and later analysis can see:

- processed vs discarded
- why it was discarded
- which contact ids were linked

Current tracked source entity types:

- `email_conversation`
- `linkedin_conversation`
- `calendar_event`

## Current heuristics

### Contacts

1. Seed all usable Outlook contacts into the enriched DB.
2. Add Outlook immutable ids as identities.
3. Add Outlook email addresses as identities when present.
4. Merge LinkedIn connections into Outlook contacts by normalized full name when the match is unique.
5. Create LinkedIn-only contacts for unmatched LinkedIn connections.
6. Prefer richer company / title data when LinkedIn has more useful values than Outlook.

### Email interactions

1. Group emails by `conversation_id`.
2. Match participants to contacts by:
   - email address identity first
   - normalized full name second
3. Discard conversations with no matched contacts.
4. Discard obvious bulk / noisy threads with too many external participants.
5. Use cleaned subjects to build a lightweight interaction title / summary.
6. Record why the thread was kept or discarded in `source_processing`.

### Calendar interactions

1. Match attendees by address / name when attendees exist.
2. If that fails, try organizer identity / organizer name.
3. If that still fails, parse the subject for names:
   - `with <name>`
   - `<self> + <name>`
   - `<self> - <name>`
   - `<name> & <name>`
4. Only create an interaction when the inferred contact match is reasonably specific.
5. Record the evidence used to justify the match.

### LinkedIn interactions

1. Group LinkedIn messages by `conversation_id`.
2. Match the other participant primarily by LinkedIn profile URL.
3. Fall back to normalized name match if needed.
4. Summarize using subject / conversation title when available.

### Contact enrichment

First pass only; keep this intentionally simple:

- **category** from strong title / tag cues such as recruiter keywords
- **strength** from identity richness, interaction volume, interaction channel diversity, and recency
- **interests** from a small keyword map over titles, companies, tags, and interaction titles

## Open questions / next iterations

- Decide whether email identities should remain in the long-term shareable graph or stay local-only.
- Add a better alias table for common shortened names and nicknames.
- Add stronger filters for newsletters, delivery notifications, and transaction emails.
- Improve calendar subject parsing for multi-person and non-English events.
- Consider a separate `contact_aliases` table if subject parsing starts needing more manual curation.

## Run log

- Initial schema and heuristic design captured here before the first enrichment run.
- First materialized run created `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.enriched.db`.
- Current first-pass output:
  - `contacts`: **848**
  - `contact_identities`: **1,260**
  - `contact_attributes`: **290**
  - `interactions`: **4,285**
  - `source_processing`: **21,990**
- Contact build details:
  - **687** Outlook contacts carried into the enriched layer
  - **6** Outlook contacts skipped because they had no usable person name
  - **67** LinkedIn connections merged into Outlook contacts after improved normalized-name matching
  - **161** LinkedIn-only contacts created
- Interaction build details:
  - **3,613** email conversations kept
  - **13,395** email conversations discarded because no contact could be matched
  - **216** email conversations discarded as too broad / multi-party for a high-confidence relationship interaction
  - **548** calendar events kept
  - **3,483** calendar events discarded because no reliable attendee / subject match was found
  - **124** LinkedIn conversations kept
  - **611** LinkedIn conversations discarded because no contact match could be established
- Concrete examples that worked:
  - `Coffee with Marco Arnold` linked to **Marco Arnold** from a full-name subject match.
  - `Bjorn + Nathan` linked to **Nathan Ornick** from attendee email identity.
  - `Phone call with Nathan` linked to **Nathan Ornick** from a unique first-name subject match.
  - `Bjorn - Axel` linked to **Axel Vergult** from attendee email identity.
- First-pass enrichment signals:
  - recruiter categorization is now correctly picking up contacts labeled like `(Recruiter)` plus title/company recruiter terms
  - interaction-based strength scoring surfaces people like **Axel Vergult**, **Nathan Ornick**, and **Seher Kosar** as strong ties
  - basic interest extraction now uses profile evidence or repeated interaction evidence rather than single mentions
  - current interest counts are still dominated by **AI (174)**, then **Recruiting (33)**, **Startups (26)**, and **Zurich (24)**
- First cleanup iteration already applied:
  - disabled name-based email matching for obviously automated sender addresses such as notification-style mailboxes
  - this removed GitHub notification false positives from the kept interaction history
- Current limitations observed from sample use-case queries:
  - `most important recruiters` already looks plausible
  - `where do I know Marco from?` already works for explicitly named calendar interactions
  - `who do I know who is into AI?` is directionally interesting but still noisy because recruiters and one-off AI-adjacent conversations can still leak in
  - `who could I have lunch with in London?` is not reliable yet because there is no dedicated location extraction pass yet; `London` currently behaves more like a weak topic tag than a true location field
