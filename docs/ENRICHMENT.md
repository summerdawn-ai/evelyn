# Enrichment

This document describes the non-deterministic (LLM-based) enrichment stages of the Evelyn pipeline. For the overall pipeline architecture and stage sequence, see [PIPELINE.md](PIPELINE.md).

---

## Interaction enrichment

After the deterministic build phase creates clean interaction records, a second pass uses an LLM to produce a privacy-safe summary and a short list of reusable topic tags for each interaction.

### What data is sent to the LLM

The LLM never receives full raw email bodies. Instead, a compact prompt is built from already-promoted metadata in the clean database plus a small amount of selected raw context per interaction type.

**Email conversations:**

- Subject, total message count, inferred direction (`from` / `to` / `exchange`)
- Up to 10 messages selected from the head and tail of the thread; longer threads lose the middle
- Each message snippet is capped at 255 characters (`body_preview` or the start of the plain body)
- Sender names are resolved to first-name-only display names before inclusion

The head-and-tail selection strategy means the opening exchange and the most recent messages are always represented, even for long threads. Full HTML bodies are unnecessary and would bloat the prompt with signatures, quoted history, and formatting noise; `body_preview` is already a clean plain-text extract.

**LinkedIn conversations:**

- Subject / conversation title, total message count, inferred direction
- Up to 8 messages (from the start of the thread), each capped at 300 characters
- Sender names resolved to display names

LinkedIn message content is usually shorter and less noisy than email, so the absolute limits are looser but the message count cap is tighter.

**Calendar events:**

- Title, location, organizer (if different from the user), user role (`organizer` / `invitee`)
- `body_preview` capped at 255 characters when present

Calendar `body_preview` covers most events adequately. A minority of events carry richer itinerary or agenda text after HTML stripping, but that detail is usually in the full body rather than the preview. Extending to the full body is a possible future improvement.

### Prompt structure

Every prompt includes:

- `Interaction type` — one of `email conversation`, `linkedin conversation`, `calendar event`
- `Participants` — first-name-only display names of the matched clean contacts
- `Primary counterpart` — for single-participant interactions, the other person's name
- `Date range` — start and end dates in a human-readable format
- `Existing description` — the deterministic description built during the collate phase
- `Name preference` instruction
- Source-specific evidence (messages, subject, direction, organizer, location)

### Response format

The LLM is instructed to return a single JSON object:

```json
{
  "summary": "<recognizable summary>",
  "topics": ["<topic1>", "<topic2>"]
}
```

The `TryParsePayload` method handles common model response wrapping (bare JSON or markdown code fences). Responses with no usable summary or topics are logged and skipped without writing anything to the database.

### Privacy rules

The system prompt enforces several privacy constraints:

- **First names only** in summaries — `"Ada"`, never `"Ada Langenfeld"` (surnames used only when two participants in the same interaction share a first name)
- **No identifiers** — no email addresses, phone numbers, URLs, order numbers, or similar technical tokens in summaries or topics
- **Sensitive content abstraction** — if the interaction touches on personal, health, legal, financial, or family matters, the summary must be deliberately vague (`"Discussed a personal matter."`) and topics broad (`"personal"`)
- **No invented detail** — the model must not add content not present in the input

### Topics storage

Topics are stored as individual rows in `interaction_attributes` with `source_method = 'llm'`, rather than as a JSON array column. This keeps topic filtering and rollup queries standard SQL joins. A separate `llm_enriched` marker row tracks enrichment progress, allowing reruns to skip already-processed interactions without rescanning the whole table.

### Model

Current model: **`openai/gpt-4.1-mini`** via OpenRouter.

A 100-row comparison against `gpt-5-nano` showed the nano-class model produced more generic, more title-parroting summaries and was more likely to lose interaction substance. `gpt-4.1-mini` also aligns with a possible future move to Microsoft Foundry. The model is specified per-agent in `agents.json` and can be overridden in `appsettings.json` without changing embedded config.

---

## LinkedIn public profile enrichment

Public LinkedIn profiles are fetched from [LinkdAPI](https://linkdapi.com) and cached in the clean database. This pass runs after the deterministic build.

### What is fetched and why

For each contact that has a `linkedin_profile_url` identity, the API returns the public profile. The following fields are promoted into queryable columns in `public_linkedin_profiles`:

| Column | Purpose |
|---|---|
| `headline` | Current job title / tagline for display |
| `summary` | Profile summary — useful for interest extraction |
| `location` | Geographic location for place-based queries (`"Who could I meet in London?"`) |
| `industry` | Industry label for sector-based filtering |
| `profile_picture_url` | Display use |
| `follower_count`, `connections_count` | Proxy signals for network size / prominence |

The full API response is preserved in `raw_json` for anything not covered by the promoted columns.

### Why this belongs in the clean database

Public profile data does not require the user's LinkedIn access token, is not sensitive, and can in principle be shared across multiple users who happen to know the same contact. Keeping it in the clean database (not the raw ingest database) separates it from personal export data and allows the cache to survive raw database rebuilds.

### Rate limiting and retry

The API tier's rate limit is read at startup and requests are paced to 90% of that limit. `429` responses are retried with backoff that respects the `Retry-After` header. `403` responses indicate exhausted credits. Already-successful rows are skipped on reruns unless `--force` is passed.
