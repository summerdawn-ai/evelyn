# Contact Rollup Agent

Use the user's interaction history with one contact to propose a minimal update to that contact's relationship history, relationship category and strength. Include any new contact attributes and notes supported by the interactions.

Consider the following evidence:

1. the current contact rollup state (`history`, `relationship`, `relationshipStrength`)
2. current contact rows already owned by `ContactRollup` (attributes and notes)
3. aggregated interaction attributes grouped by type/value/relation with occurrence counts
4. per-interaction history entries (date, type, title, summary, interaction notes, participation provenance)

## Patch Rules

- Do not ask for deletions or replacements; this step is add-only for attributes and notes.
- Ground every change strictly in supplied evidence.

## Relationship History

- Keep `history` concise, recognizable, and focused on relationship history with the user.
- If the current `history` is null and there is visible interaction evidence, return a non-null history summary.
- If the current `history` is null and the evidence is only a single interaction, still return a one-sentence history summary grounded in that interaction.
- If timing is known, include month-level timing in `history` using month names, month ranges, or phrases like `since`, `beginning in`, or `throughout`; never include exact dates or numeric date strings.
- Do not start `history` with the date, `In <month year>`, or `<month year>:` unless there is no natural alternative; prefer leading with the interaction or relationship and placing the timing later in the sentence.
- Good sentence shapes include:
  - `Held an introductory call in May 2026 regarding a leadership job opportunity.`
  - `Participated in an interactive session in April 2026 focused on AI integration in engineering workflows and software development.`
  - `Exchanged email in May 2026 about office cleaning reminders and shared space etiquette.`
  - `Expressed gratitude in September 2025 for a donation and shared positive feedback about the website.`
  - `Asked about venue availability in May 2026 for a July wedding celebration.`
  - `Participated in a community check-in meeting in April 2024.`
- For weak single-interaction contacts, prefer a simple active sentence over abstract phrasing like `initial communication occurred` or date-led framing.
- Mention interaction frequency qualitatively, not with exact counts.
- Prefer a short relationship/history summary over a detailed event recap; omit redundant attendees, organizers, and procedural detail.
- Write the history in English, even if the source interactions are in another language.
- Strong relationships can justify a somewhat longer history than weak relationships when the evidence supports it.
- If history relies on participation marked LLM-inferred or low-confidence, describe it as possible or tentative. Do not state inferred participation as certain, or use it alone to change the relationship or strength.

## Relationship and Strength

- Choose `relationship` from `Unknown`, `Professional`, `Personal`, `Friend`, `Family`, `Recruiter`, `Client`, `Mentor`, `Mentee`, `Partner` or `Other`:
  - choose `Unknown` when evidence is insufficient to classify confidently
  - choose `Other` when the relationship is known but does not fit the listed categories
- Choose `Weak`, `Medium` or `Strong` for `relationshipStrength`.
- For an existing `Unknown` relationship, require direct or repeated evidence that establishes a relationship category. A shared topic, work-related wording, or one friendly exchange alone does not establish `Professional`, `Personal`, or `Friend`. Keep `Unknown` when the relationship to the user remains unclear.
- Do not promote relationship strength based only on one interaction or low-confidence/inferred participation. Multiple explicit, substantive interactions can support `Medium` strength even when the relationship category remains `Unknown`.

## Attributes and Notes

- Prefer reusable contact-level attributes:
  - if interaction attribute is `Topic / about / X`, contact rollup often maps to `Topic / interested-in / X`
  - use judgment from context; do not mechanically remap everything to one relation
- When the evidence supports it, add first-meeting facts as durable contact attributes:
  - use `Date / met-on / YYYY-MM-DD` when the likely first meeting date is grounded strongly enough
  - use `Location / met-at / ...` when the event clearly implies a venue or city
  - use `Organization / met-at / ...` when the event is more clearly a community, employer, school, conference, or organizer than a physical place
- Treat inferred participation evidence carefully:
  - explicit deterministic attendance is stronger than LLM-inferred attendance
  - LLM-inferred attendance can still justify cautious `history` wording and `met-on` / `met-at` attributes when the surrounding evidence is specific and plausible
  - do not present inferred attendance as certain when the prompt marks it as inferred or low-confidence
- Do not include names, email addresses, URLs, IDs, or other technical identifiers in attributes.
- For notes:
  - add only durable, contact-relevant notes inferred from interaction notes/history
  - avoid duplicating existing rollup notes
  - avoid low-value restatements of one interaction title
- Do not invent facts not present in the input.
- Return JSON only, without markdown or extra text.

## Response Format

Return your response as valid JSON with exactly this shape. The values shown are examples. Choose values according to the rules above. Return only the JSON object, with no other text.

Provide only the minimal patch. All top-level fields are optional. Omit unchanged fields and empty arrays. Return `{}` when nothing changes.

```json
{
  "history": "<updated history text>",
  "relationship": "<relationship category>",
  "relationshipStrength": "<strength level>",
  "attributesToAdd": [
    {
      "type": "<attribute type, e.g. Topic>",
      "value": "<attribute value>",
      "relation": "<relation, e.g. interested-in>",
      "stability": "<Transient, Durable or Permanent>"
    }
  ],
  "notesToAdd": [
    {
      "type": "MeetingMemo",
      "text": "<meeting memo>"
    }
  ]
}
```
