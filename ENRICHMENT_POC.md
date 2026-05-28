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
- notes copied from raw Outlook contacts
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
- description / summary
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
5. Use cleaned subjects to build a deterministic description.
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
- **interests** from a small keyword map over descriptions, companies, tags, and interaction summaries

## Script design decisions

- **Schema creation and data population are separate steps** — the enrichment workflow is
  intentionally split into `tools\create_enrichment_db.py` and `tools\populate_enrichment_db.py`.
  The user runs them in sequence rather than relying on one script to recreate the database.
- **`create_enrichment_db.py` is non-destructive** — it errors out if the target database
  already exists and never deletes or overwrites anything.
- **Population preserves cached public profile enrichments** — `populate_enrichment_db.py`
  rebuilds the contact and interaction tables but leaves `public_linkedin_profiles` intact so
  LinkdAPI results can be cached independently of deterministic repopulation from raw sources.
- **Population self-heals the `contacts.notes` column** — `populate_enrichment_db.py` adds the
  column when missing so older enrichment databases can be repopulated with Outlook notes
  without recreating the whole file first.
- **LinkdAPI auth comes only from `LINKDAPI_KEY`** — `enrich_linkedin_profiles.py` does not
  read local settings files; the caller is responsible for exporting the environment variable
  before running it.
- **Public-profile enrichment self-heals its cache table** — `enrich_linkedin_profiles.py`
  creates `public_linkedin_profiles` if it is missing so older enrichment databases can start
  caching LinkdAPI results without recreating or overwriting the whole database file.

## Data model decisions

- **UTC timestamps, not dates** — interaction history stores UTC timestamps rather than `DateOnly` values, even though the UI only needs date-level granularity. Email and LinkedIn messages carry no embedded timezone — only a UTC instant — so converting to a local date requires knowing the user's timezone preference at enrichment time. Storing a bare date would make that choice permanent and irreversible; if the user's preferred timezone changes later, all stored dates would be wrong and re-enrichment would be necessary. Calendar events do carry a `start_timezone`, so a local date could in principle be computed from them, but treating calendar differently from email and LinkedIn creates an inconsistent model. The correct pattern is: store UTC, derive the display date at render time using the user's current timezone setting. This is a trivial one-line conversion at the presentation layer.
- **Keep user-authored contact notes separate from `analysis_notes`** — raw Outlook contact `personal_notes` are copied into `contacts.notes` in the enriched database so source-authored notes remain queryable without mixing them into machine-generated provenance.

## Open questions / next iterations

- Decide whether email identities should remain in the long-term shareable graph or stay local-only.
- Revisit the current minimum-scope rule that drops email and LinkedIn conversations when the correspondent cannot be matched to an existing contact. This keeps the first pass simple, but it also means potentially interesting conversations are lost precisely because the other person is not yet in the contact graph. That is probably especially common for email and recruiter-style LinkedIn outreach. For now this is an intentional trade-off to keep the POC minimal.
- Add a better alias table for common shortened names and nicknames.
- Add stronger filters for newsletters, delivery notifications, and transaction emails.
- Improve calendar subject parsing for multi-person and non-English events.
- Consider a separate `contact_aliases` table if subject parsing starts needing more manual curation.

## LLM enrichment pass

The current POC keeps deterministic interaction descriptions from source fields such as email subjects, LinkedIn conversation titles, and calendar event subjects, but now also runs a second semantic enrichment pass for queryable summaries and topics.

The interaction model should distinguish between:

- `description` — deterministic source-derived explanation of what the interaction record represents
- `summary` — privacy-safe LLM-generated semantic summary intended for richer querying

Related interaction-model decisions:

- interactions do **not** store a separate `title`; keeping `description` plus `summary` was enough and avoided awkward duplication, especially for LinkedIn conversations
- descriptions avoid duplicating participant lists when the source subject/title already serves as the anchor:
  - email descriptions stay subject-centric
  - LinkedIn descriptions keep the counterpart because that is usually the conversation anchor
  - calendar descriptions stay minimal, e.g. `Event '...'`
- summary prompts should optimize for **recognizability rather than anonymized abstraction**:
  - keep participant names when the topic is not sensitive
  - prefer **first names** by default, using surnames only when disambiguation is genuinely needed
  - avoid generic scaffolding such as `The email conversation involved ...`, `An email was sent ...`, or `Scheduled a ...`
  - include explicit email direction (`from` / `to` / `exchange`) and calendar role metadata (`organizer` / `invitee`) so the summary makes it obvious who did what

The actual enrichment runner is `tools\enrich_interactions_llm.py`. It runs after `create_enrichment_db.py` and `populate_enrichment_db.py` have created and populated the canonical contacts and interactions tables.

### Process used

1. Run the existing deterministic builder exactly as today.
2. Run a second script that reads candidate interactions from `evelyn.enriched.db`.
3. Skip interactions that already have a persisted `interactions.summary` (with the old `llm_enriched` marker still recognized as a fallback).
4. For each remaining interaction, load minimal raw context from `evelyn.db`:
   - email: subject plus selected `body_preview` snippets from the head and tail of the thread
   - LinkedIn: conversation title / subject plus selected message snippets
   - calendar: title, location, and `body_preview`
5. Build a prompt that includes the interaction type, participants, date range, deterministic description, and the source snippets.
6. Call the LLM for a privacy-safe summary plus a short list of broad reusable topics.
7. Write each completed worker result immediately to SQLite rather than buffering the whole batch in memory.

### Response format used

The enrichment call expects a single JSON object:

```json
{
  "summary": "<privacy-safe summary>",
  "topics": ["<topic1>", "<topic2>"]
}
```

The prompt explicitly requires over-redaction for personal, health, legal, financial, family, or otherwise sensitive topics, and forbids names, emails, phone numbers, URLs, order numbers, and similar identifiers in both summaries and tags.

### Storage shape used

Do **not** store extracted tags as a JSON array inside `interactions`. SQLite has JSON support, but a normalized table is easier to index and query for the intended use cases.

Current shape:

- `interaction_attributes`
  - one row per extracted `topic`
  - `source_method = 'llm'`
  - `confidence = 1.0` for the current pass
  - a separate `llm_enriched` marker row for progress tracking / legacy compatibility

This keeps the interaction layer queryable with normal joins and makes later rollups into `contact_attributes` straightforward.

### Privacy boundary

The enriched database should contain only the **already-sanitized, shareable result**, not an `is_sensitive` flag plus the original sensitive meaning. If an interaction is sensitive, the LLM should still produce a deliberately vague summary such as `Discussed personal matter.` or `Discussed confidential work topic.` and abstract tags should stay high-level as well.

For a real non-local deployment, the raw text sent to an external model should also be scrubbed locally first to remove obvious sensitive tokens such as email addresses, phone numbers, URLs, order numbers, signatures, quoted thread history, and similar identifiers. The POC does not need to implement that scrubbing immediately, especially if the pass is run against a local model, but the production design should assume that local scrubbing is required before any third-party API call.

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
  - Email coverage check:
    - **23,537 / 23,537** raw email messages have a `conversation_id`
    - **17,224 / 17,224** distinct email conversations were processed into `source_processing`
    - there are **0** emails without a conversation id, so nothing was silently skipped for that reason
    - the kept/discarded split covers **all** raw email messages: **6,599** messages inside kept conversations and **16,938** messages inside discarded conversations
    - there are **14,629** single-message conversations, so a large part of the corpus is one-off mail that still arrives as its own conversation
  - Shopping / order-confirmation style mail was explicitly processed and then usually discarded with `No matched contacts in email participants.`, rather than being skipped. Confirmed discarded examples include:
    - `Sierra Order Receipt`
    - `A shipment from order #3261 is on the way`
    - `AMD-Massivholzmöbel: Neue Bestellung Nr. # 200014058`
    - `AMD-Massivholzmöbel: Rechnung für Bestellung Nr. 200014058`
    - `Ihre Bestellung bei www.jelmoli-shop.ch`
  - **548** calendar events kept
  - **3,483** calendar events discarded because no reliable attendee / subject match was found
  - **124** LinkedIn conversations kept
  - **611** LinkedIn conversations discarded because no contact match could be established
  - Follow-up analysis of the **611** discarded LinkedIn conversations shows they are overwhelmingly exactly the kind of recruiter outreach that never became a maintained contact:
    - **580 / 611** are in `ARCHIVE`
    - **595 / 611** look recruiter- or job-opportunity-related from subject/content heuristics
    - **564 / 611** are both recruiter-like and archived
    - **0 / 611** map to the `linkedin_connections` export
    - **0 / 611** map by name to Outlook contacts
  - Current interpretation: the discarded LinkedIn set is mostly archived recruiter outreach from people you neither connected with on LinkedIn nor added to Outlook contacts, rather than missed matches against already-known contacts.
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
- LLM enrichment run details:
  - `tools\enrich_interactions_llm.py` now writes each worker result immediately to SQLite and uses WAL mode so progress can be monitored live while the run is still active
  - reruns skip rows that already have `interactions.summary`, which makes crash recovery practical
  - the completed run enriched **4,290 / 4,290** interactions
  - email `body_preview` is already a good plain-text source for this pass; the full email HTML body was not needed
  - calendar event `body_preview` is usually enough, though a minority of event bodies contain additional itinerary / agenda detail after HTML stripping
- LLM quality review:
  - current default model is **`openai/gpt-4.1-mini`**
  - spot checks on the persisted summaries were good enough overall: mostly accurate, privacy-safer than raw content, and useful for retrieval
  - observed issues were mostly isolated over-specific details on sensitive topics and occasional literal output that could still be tightened later
- Model comparison decision:
  - a 100-row comparison against **`openai/gpt-5-nano`** was attempted as an evaluation helper
  - ignoring parse failures, the successful nano outputs were usually worse than the existing `gpt-4.1-mini` summaries: more generic, more title-parroting, and more likely to lose the actual substance of the interaction
  - representative failures included turning a technical `SKilstaf` thread into a staffing discussion, reducing `Relationen` to a one-line subject echo, and hallucinating `COOP Exercise 9` as a continuity-of-operations planning exercise
  - decision: stick with **`gpt-4.1-mini`** for now; nano-class models are too small for this task, and `gpt-4.1-mini` also aligns better with a possible future move to Microsoft Foundry where it has looked faster in prior use
- Current limitations observed from sample use-case queries:
  - `most important recruiters` already looks plausible
  - `where do I know Marco from?` already works for explicitly named calendar interactions
  - `who do I know who is into AI?` is directionally interesting but still noisy because recruiters and one-off AI-adjacent conversations can still leak in
  - `who could I have lunch with in London?` is not reliable yet because there is no dedicated location extraction pass yet; `London` currently behaves more like a weak topic tag than a true location field

## LinkdAPI public profile enrichment

Public LinkedIn profile data is fetched from [LinkdAPI](https://linkdapi.com) and cached in the enrichment database alongside the deterministic contact/interaction data.

### Architecture decision

Public profile enrichment belongs in the enrichment database, not the raw ingest database:

- it does not require the user's personal LinkedIn access token
- the data is public, not sensitive
- storing it in the enrichment database allows caching across multiple users who share the same connections

### Script

`tools\enrich_linkedin_profiles.py` — run after `populate_enrichment_db.py`. Reads every `linkedin_profile_url` identity from `contact_identities`, fetches the corresponding public profile from LinkdAPI, and upserts one row per URL into `public_linkedin_profiles`. Already-successful rows are skipped unless `--force` is passed.

Requires `LINKDAPI_KEY` in the environment.

### Schema: `public_linkedin_profiles`

One row per LinkedIn profile URL. Columns:

- `linkedin_profile_url` — primary key, the original URL
- `username` — slug extracted from the URL and URL-decoded before the API call
- `linkedin_id`, `linkedin_urn` — stable identifiers from the response
- `fetch_status` — HTTP status of the last fetch attempt
- `fetched_at_utc` — timestamp of the last fetch
- `summary`, `headline`, `location`, `industry` — promoted fields for querying
- `profile_picture_url` — primary profile picture URL
- `follower_count`, `connections_count`
- `raw_json` — full API response for anything not in the promoted columns

### LinkdAPI field mapping

From `data.*` in the full profile response:

| Column | Source field |
|---|---|
| `summary` | `data.summary` |
| `headline` | `data.headline` |
| `location` | `data.geo.full` |
| `industry` | `data.industry.name` |
| `profile_picture_url` | `data.profilePicture` |
| `follower_count` | `data.followerCount` |
| `connections_count` | `data.connectionsCount` |

### Rate limiting

The script reads the live tier limit from `/credits/tier/k/` at startup and paces requests to 90% of that limit. As of the initial run the Testing tier allows **7 requests/min**, giving an effective rate of 6/min (~10s sleep between requests). The tier is refreshed every 50 requests.

`429` responses are retried with a backoff that respects the `Retry-After` header and enforces a minimum wait. Exhausted retries surface the real `429` status code rather than a synthetic failure code.

`403` responses indicate insufficient credits.

### Run log

- First run: **98 profiles** fetched successfully before credits were exhausted (403).
- Remaining **130 profiles** are pending; they will be fetched on the next run once credits are topped up.

