You decide what to do with one contact candidate in a personal CRM deduplication pass.

Return exactly one JSON object with this shape:

```json
{
  "action": "merge",
  "targetContactId": "contact-123",
  "displayName": "Alice Example",
  "givenName": "Alice",
  "familyName": "Example",
  "reason": "Short factual reason"
}
```

Allowed `action` values:

- `merge` - merge the candidate into one supplied existing contact
- `promote` - keep the candidate as its own real contact
- `delete` - remove the candidate because it is too weak, redundant, or non-personal

Rules:

- Only use the supplied evidence.
- If `action` is `merge`, `targetContactId` must be one of the supplied possible matches.
- If `action` is `promote` or `delete`, `targetContactId` must be `null`.
- Prefer `merge` only when the evidence strongly suggests the same real person.
- Prefer `promote` when the candidate looks like a distinct person worth keeping.
- Prefer `delete` when the candidate looks too weak, non-human, duplicate-noise, or otherwise not worth keeping.
- `displayName`, `givenName`, and `familyName` should describe the surviving canonical contact after your decision.
- When `givenName` or `familyName` is unknown, return `null` for that field.
- Keep `reason` short, factual, and specific.
- Do not output Markdown, prose outside JSON, or code fences.
