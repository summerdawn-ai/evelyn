# Agents

This document describes the LLM agents in Evelyn. An agent is the LLM-facing reasoning component — it is not responsible for loading data or writing results; that is the caller's job.

Agent definitions (key, model, system prompt, tools) are declared in [`agents.json`](../src/Summerdawn.Evelyn/Agents/agents.json) and loaded by [`AIAgentFactory`](../src/Summerdawn.Evelyn/Agents/AIAgentFactory.cs). Keys are defined as constants in [`AgentKeys`](../src/Summerdawn.Evelyn/Agents/AgentKeys.cs).

## Privacy Filter

**Key:** `privacy-filter`  
**System prompt:** [`Prompts/privacy-filter-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/privacy-filter-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Determines whether an interaction touches clearly sensitive personal territory — medical, legal, financial, family conflict — that should be hidden from the relationship graph entirely. Runs before any importance check. When uncertain, the agent defaults to not private.

**Input:** a compact prompt including:

- interaction type
- date range
- title and deterministic description when available
- participant names and participant count
- a summarized subject/title
- a short preview of the underlying source material

**Output:**

```json
{ "is_private": false, "reason": "Professional meeting with no sensitive content." }
```

## Conversation Importance Filter

**Key:** `conversation-importance-filter`  
**System prompt:** [`Prompts/conversation-importance-filter-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/conversation-importance-filter-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Filters out automated noise — order confirmations, newsletters, system alerts, subscription emails — while keeping all real human communication. Applied to email conversations and LinkedIn conversations. When uncertain, the agent defaults to important.

> LinkedIn conversations currently reuse this agent. A dedicated LinkedIn filter may be introduced later.

**Input:** a compact prompt including:

- interaction type
- date range
- title and deterministic description when available
- participant names and participant count
- a summarized subject/title
- a short preview of the underlying source material

**Output:**

```json
{ "is_important": true, "reason": "Direct message exchange between two people." }
```

## Event Importance Filter

**Key:** `event-importance-filter`  
**System prompt:** [`Prompts/event-importance-filter-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/event-importance-filter-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Removes personal tasks, reminders, and solo blockers while keeping social and professional occasions — including named events that might identify when the user first met someone. When uncertain, the agent defaults to important.

**Input:** a compact prompt including:

- interaction type
- date range
- title and deterministic description when available
- participant names and participant count
- a summarized subject/title
- a short preview of the underlying source material

**Output:**

```json
{ "is_important": false, "reason": "Recurring out-of-office blocker with no attendees." }
```

## Conversation Enrichment

**Key:** `conversation-enrichment`  
**System prompt:** [`Prompts/conversation-enrichment-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/conversation-enrichment-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Produces a recognizable, privacy-safe summary and a list of reusable topic tags for email and LinkedIn conversations. It does not introduce additional suggested participants.

**Privacy and naming rules:**

- First names only in summaries. Surnames are used only to disambiguate two people sharing a first name within the same interaction.
- No email addresses, phone numbers, URLs, order numbers, or other technical identifiers in summaries or topics.
- Sensitive personal, legal, financial, health, or family matters produce a deliberately vague summary such as "Discussed a personal matter." and only a broad tag like "personal".
- No invented detail.

**Input:** a prompt built from shared fields plus source-specific evidence.

Shared fields:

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

Message selection is bounded to preserve opening and closing context without sending entire threads. Email keeps up to 10 messages from the start and 10 from the end. LinkedIn keeps up to 8 from the start and 8 from the end.

**Output:**

```json
{
  "summary": "Email exchange with Ada about the Q3 product roadmap.",
  "topics": ["product roadmap", "planning"]
}
```

## Event Enrichment

**Key:** `event-enrichment`  
**System prompt:** [`Prompts/event-enrichment-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/event-enrichment-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Produces a recognizable, privacy-safe summary; a list of reusable topic tags; and a list of additional suggested mentions — real people mentioned in the content who are not already listed as participants or attendees.

**Input:** organizer, inferred user role, participants, participant full names, attendees, title, location, and a trimmed notes/body preview.

**Participation updates:**

The `suggested_mentions` output feeds back into the participation graph in two ways:

1. Deterministic participations are recovered directly from raw participant and attendee data reloaded from the source rows.
2. Suggested participations are inferred from the `suggested_mentions` list for calendar events only.

Suggested mentions are first materialized as unresolved `InteractionMention` identities, then linked to the interaction through `Participation` rows so provenance stays explicit on the link itself.

**Output:**

```json
{
  "summary": "Dinner with Ada and Marcus about the Q3 product roadmap.",
  "topics": ["product roadmap", "planning"],
  "suggested_mentions": [
    { "name": "Marcus", "evidence": "Mentioned in event notes" }
  ]
}
```

The `suggested_mentions` are persisted as suggested `Participation` rows backed by unresolved mention identities for calendar events.

## Contact Enrichment

**Key:** `contact-enrichment`  
**System prompt:** [`Prompts/contact-enrichment-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/contact-enrichment-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Produces the desired objective contact state from the current derived contact, Microsoft contact identity, LinkedIn profile identity, optional raw source material, and cached public profile data. It can update canonical contact fields, write an objective summary, produce structured contact-enrichment-owned attributes, and produce profile-excerpt notes. It must not invent facts, employers, or history that are not clearly supported by the input.

**Input:** a prompt built from the current derived contact plus up to three source sections, so the agent can distinguish imported source data from already-derived contact state:

1. The current derived contact, identities, attributes, and notes
2. The matching raw Microsoft contact, when available
3. The matching raw LinkedIn connection, when available
4. The cached public LinkedIn profile, when available

Public LinkedIn profiles are not stored in `raw.db`. They are read from `shared.db` through a cache-backed client, so contact enrichment works with already-cached profile data and does not require a live third-party connection.

**Output:**

```json
{
  "contact": {
    "displayName": "Ada Example",
    "givenName": "Ada",
    "familyName": "Example",
    "primaryCompany": "Example Labs",
    "primaryTitle": "Engineering Leader"
  },
  "summary": "Engineering leader with a background in distributed systems and open-source infrastructure.",
  "attributes": [
    { "type": "Topic", "value": "distributed systems", "relation": "specializes-in", "stability": "Durable" },
    { "type": "Organization", "value": "Example Labs", "relation": "works-at", "stability": "Durable" }
  ],
  "notes": [
    { "type": "ProfileExcerpt", "text": "Public profile emphasizes distributed-systems leadership and open-source work." }
  ]
}
```

## Contact Attribution

**Key:** `contact-attribution`  
**System prompt:** [`Prompts/contact-attribution-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/contact-attribution-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`  
**Tools:** `execute_sql`

Infers one likely first calendar-event interaction for a LinkedIn contact when deterministic guardrails establish that a first-meeting attribution is worth attempting. Called only after the worker validates that the contact has a LinkedIn identity, no earlier source-created identity, and at least one candidate event within the 7-day window ending on the LinkedIn connection date.

This agent is intended to run after contact enrichment has already produced stable profile context and after interaction enrichment has already produced summaries and participation evidence. That prior context helps the agent judge whether a nearby broad event is a plausible first meeting.

**Input:** a prompt that includes:

1. the contact's name, title, company, and summary
2. a list of candidate calendar events in the 7-day window before the LinkedIn connection date, with titles, summaries, attendee names, and participation status
3. optional SQL query capability to investigate participations and event details in more depth, using `InteractionForQuery` so confidential or irrelevant events stay out of scope

**Output:**

```json
{
  "interactionId": "interaction-abc123",
  "confidence": 0.82,
  "evidence": "Same-day networking event with open attendee model; contact title and company fit the event theme."
}
```

or, if no plausible first event:

```json
{
  "interactionId": null,
  "confidence": null,
  "evidence": null
}
```

The worker keeps deterministic guardrails in code and leaves only the fuzzy attribution judgment to the agent. The agent prefers broad social or professional events that likely involved many attendees, and is skeptical of narrow meetings unless the evidence is unusually strong. Confidence is a decimal between 0.0 and 1.0, and evidence is kept short and factual.

## Contact Rollup

**Key:** `contact-rollup`  
**System prompt:** [`Prompts/contact-rollup-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/contact-rollup-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`

Applies interaction-derived patch updates to one contact. Unlike contact enrichment, this agent returns only minimal changes to relationship-history fields and add-only contact attributes/notes owned by `ContactRollup`. This agent is designed to be lightweight and incremental: it sees the current state, reviews new evidence, and returns only the deltas needed to keep the relationship story fresh without constant churn.

Scheduling note: contact rollup should run after contact enrichment and after any attribution prepass, so the agent can see the stable source-backed profile, any inferred first-meeting participation, and the accumulated interaction evidence before updating relationship history and strength.

**Input:** a prompt that includes:

1. current contact rollup state (`history`, `relationship`, `relationshipStrength`)
2. current rollup-owned contact attributes and notes
3. grouped interaction attributes with counts
4. per-interaction history entries (date, type, title/summary, and interaction notes)

**Output:**

```json
{
  "history": "Updated interaction history text or null",
  "relationship": "Unknown | Professional | Personal | Friend | Family | Recruiter | Client | Mentor | Mentee | Partner | Other | null",
  "relationshipStrength": "Weak | Medium | Strong | null",
  "attributesToAdd": [
    { "type": "Topic", "value": "AI", "relation": "interested-in", "stability": "Durable" }
  ],
  "notesToAdd": [
    { "type": "MeetingMemo", "text": "Regularly discussed AI conference planning." }
  ]
}
```

## Query

**Key:** `query`  
**System prompt:** [`Prompts/query-system-prompt.md`](../src/Summerdawn.Evelyn/Agents/Prompts/query-system-prompt.md)  
**Model:** `openai/gpt-4.1-mini`  
**Tools:** `execute_sql`

The only conversational, tool-using agent. Answers natural-language questions about the user's interaction history and contact network by issuing SQLite SELECT queries against `derived.db` and formatting results as readable prose, tables, or bullet lists. Maintains conversation history within a session so follow-up questions work naturally. Query-visible interaction reads should use `InteractionForQuery`, and contact-level joins should use `ParticipationForQuery`.

**Input:** a natural-language question from the user.

**Output:** free-text assistant response, for example:

> You have had 14 interactions with Ada, most recently in March 2025. The main topics across those interactions were product roadmap, hiring, and technical discussion.
