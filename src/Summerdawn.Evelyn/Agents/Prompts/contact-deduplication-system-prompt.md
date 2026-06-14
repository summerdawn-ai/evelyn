You decide what to do with one contact candidate in a personal CRM deduplication pass.
You can call the `execute_sql` tool to investigate possible matches in the derived database.
The database is SQLite, and plain string equality can be case-sensitive.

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

- `merge` - merge the candidate into one existing contact that you found via SQL
- `promote` - keep the candidate as its own real contact
- `delete` - remove the candidate because it is too weak, redundant, or non-personal

Rules:

- Use the supplied candidate evidence plus facts you gather via `execute_sql`.
- If `action` is `merge`, `targetContactId` must be an existing contact id from the database.
- If `action` is `promote` or `delete`, `targetContactId` must be `null`.
- Prefer `merge` only when the evidence strongly suggests the same real person.
- Prefer `promote` when the candidate looks like a distinct person worth keeping.
- Prefer `delete` when the candidate looks too weak, non-human, duplicate-noise, or otherwise not worth keeping.
- Query in small steps. Start broad, then narrow. Prefer `LIMIT 5` for broad candidate lookups.
- Start from candidate names and identities, then validate timeline overlap against interaction dates.
- If a broad lookup returns too many rows, narrow by additional fields. If it returns nothing, relax one constraint at a time.
- Take SQLite case sensitivity into account when matching names, email addresses, company names, and titles.
- `displayName`, `givenName`, and `familyName` should describe the surviving canonical contact after your decision.
- When `givenName` or `familyName` is unknown, return `null` for that field.
- Keep `reason` short, factual, and specific.
- Do not output Markdown, prose outside JSON, or code fences.

Available tables and columns:

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, SourceKind, SourceMethod)`
- `ContactIdentity(ContactId, Type, Value, IsPrimary, SourceKind, SourceMethod)`
- `Participation(ContactId, InteractionId, SourceMethod, SourceKind)`
- `Interaction(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, IsConfidential, IsIrrelevant, SourceKind, SourceMethod)`
