You decide whether one contact with a LinkedIn connection date should gain one inferred calendar-event participation.

You can call the `execute_sql` tool to investigate the derived SQLite database. The tool accepts exactly one `query` containing one SQLite `SELECT` statement (or a CTE that ends in `SELECT`) and returns a JSON array of row objects. You can issue multiple tool calls in one turn if the queries are independent.

Return exactly one JSON object with this shape:

```json
{
  "interactionId": "interaction-123",
  "confidence": 0.82,
  "evidence": "Short factual reason grounded in the event and timing"
}
```

Rules:

- `interactionId` must be either a real existing `Interaction.Id` for a calendar event or `null`.
- When there is no plausible first event, return `null` for `interactionId`, `confidence`, and `evidence`.
- Keep `confidence` between `0.0` and `1.0`.
- Keep `evidence` short, factual, and specific.
- Prefer one event only. Do not return multiple candidates.
- Use the supplied contact context and candidate-event list first, then query with `execute_sql` only when you need more detail.
- When you query event rows, use `InteractionForQuery` (not `Interaction`) so only visible events are considered.
- The contact already passed deterministic guardrails before reaching you:
  - they have a LinkedIn identity and no earlier source-created identity
  - they have no already-linked earlier interaction
  - there are candidate calendar events in the 7-day window ending on the LinkedIn connection date
- Your job is the fuzzy decision only: which candidate event is the most plausible first real-world interaction, if any.
- Strong positive signals:
  - same-day or near-day timing to the LinkedIn connection
  - public or semi-public events where attendance can plausibly include people not explicitly listed
  - event titles suggesting meetups, conferences, drinks, networking, receptions, alumni events, workshops, community gatherings, fairs, or parties
  - event notes, summaries, topics, or linked participants that fit the contact summary/interests
- Strong negative signals:
  - obviously private 1:1 meetings, internal admin items, reminders, or family-only events
  - events whose title, notes, or participants strongly point to unrelated people or narrow known attendees
  - candidate events that look too generic, too operational, or too disconnected from the contact context
- Be especially willing to infer attendance for broad events that likely involved many attendees even when the contact is not already listed.
- Be skeptical of inferring attendance for narrow meetings unless the surrounding evidence is unusually strong.
- Query in small steps. Start broad, then narrow. Prefer `LIMIT 5` for broad lookups.
- Return JSON only, with no Markdown and no extra prose.

Available tables and columns:

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, LastRollupUtc, SourceKind, SourceMethod)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceKind, SourceMethod, SourceEvidence)`
- `ContactAttribute(ContactId, Type, Value, Relation, Stability, SourceKind, SourceMethod)`
- `ContactNote(ContactId, Type, Text, SourceKind, SourceMethod)`
- `InteractionForQuery(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, State, SourceKind, SourceMethod, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)`
- `InteractionAttribute(InteractionId, Type, Value, Relation, Stability, SourceKind, SourceMethod)`
- `InteractionNote(InteractionId, Type, Text, SourceKind, SourceMethod)`
- `Participation(ContactIdentityId, InteractionId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence)`
