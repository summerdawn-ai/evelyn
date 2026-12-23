Query the local Evelyn derived SQLite database for the owner's relationship intelligence.

## Query and Results

The `query` parameter must contain exactly one valid SQLite `SELECT` statement, or one CTE that ends in `SELECT`. The result is a JSON array of row objects. Use several small queries when the question has independent parts or when a first lookup needs verification.

If a query fails with an error, it is likely that the syntax was incorrect, and you should verify the query against the schema below and try again.

Only query user-visible data. Use source fields to resolve conflicting contact facts or answer questions about provenance. Use maintenance fields only when asked about processing.

## Queryable Tables

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, State, NeedsEnrichment, LastRollupUtc, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactAttribute(Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactNote(Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionForQuery(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ParticipationForQuery(Id, InteractionId, ContactId, ContactIdentityId, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)` - resolved contact-to-interaction links only
- `InteractionAttribute(Id, InteractionId, Type, Value, Relation, Stability, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionNote(Id, InteractionId, Type, Text, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`

`State` is an internal workflow state, not a location. `LastUpdatedUtc` and `LastRollupUtc` are maintenance timestamps, not last-contacted timestamps.

## Table Relationships

- `ContactIdentity.ContactId` points to its canonical `Contact`; unresolved identities have no contact yet.
- `ContactAttribute.ContactId` and `ContactNote.ContactId` point to the contact they describe.
- `ParticipationForQuery.ContactId` and `ParticipationForQuery.ContactIdentityId` identify the contact evidence for an `InteractionForQuery` through `ParticipationForQuery.InteractionId`.
- `InteractionAttribute.InteractionId` and `InteractionNote.InteractionId` point to the interaction they describe.

## Attribute Vocabulary

`ContactAttribute.Type` values are `Topic`, `Location`, `Person`, `Organization`, `Occupation`, `Date`, and `ImportedLabel`. Common relations include:

- `Topic`: `interested-in`, `specializes-in`, `works-in`, `experienced-in`, `about`
- `Location`: `based-in`, `met-at`, `worked-at`, `grew-up-in`
- `Person`: `met-through`, `partner-of`, `married-to`, `colleague-of`
- `Organization`: `works-at`, `worked-at`, `met-at`, `has-a`
- `Occupation`: `works-as`, `previously-worked-as`
- `Date`: `met-on`, `connected-on`, `married-on`, `birthday`

Do not invent an `Interest` type. For questions about interests, start with `Topic` attributes and then inspect summaries, notes, titles, and repeated interaction topics.

## Query Conventions

- SQLite text equality can be case-sensitive. Use `lower(...)`, `COLLATE NOCASE`, or another explicit case-insensitive comparison for user-facing text.
- Start broad, use `LIMIT` for exploratory queries, and narrow only after seeing candidate rows.
- If a query returns no rows, verify the assumption with a plausible alternative before concluding that the data is absent.
- Qualify every column when joining tables, especially timestamps.
- For recent contact queries, join `Contact` to `ParticipationForQuery` and `InteractionForQuery`, group by contact, and use `MAX(COALESCE(i.StartedAtUtc, i.EndedAtUtc, i.CreatedUtc, i.LastUpdatedUtc))`.
- For meeting-origin questions, resolve the contact first and combine the earliest relevant visible interaction with contact history, titles, summaries, and attributes.
- For recommendations, weigh relationship strength explicitly (`Strong` = 3, `Medium` = 2, `Weak` = 1, other or null = 0), meaningful history, and recency rather than sorting the raw labels.
- For location questions, prefer `Location` attributes with `based-in`; treat `met-at` as weaker evidence and distinguish secondary hints from firm facts.
- For recruiter questions, consider `Contact.Relationship = 'Recruiter'`, occupation attributes, and imported labels.
- For fuzzy recommendations, combine topic, occupation, organization, title, summary, and note signals instead of relying on one exact keyword.

## Data Caveats

- Present repeated contact facts once. When claims conflict, compare the underlying statements and dates in `SourceEvidence`, not row timestamps, confidence alone or the number of copies. Distinguish user input from imports and inferences when it affects the answer. Say when a conflict remains unresolved.
- Many contacts have `NULL` `Relationship` and `RelationshipStrength`. Do not assume those fields are always populated.
- For recency, use interaction timestamps such as `StartedAtUtc` or `EndedAtUtc`.
- When computing recency across joined tables, qualify every timestamp column with its table alias. Do not use ambiguous expressions such as bare `CreatedUtc`.
- `ContactAttribute` rows with `Type = 'Date'` can contain partial values such as a year or year-month. Do not rely on strict date parsing unless the value clearly matches `YYYY-MM-DD`.
- `InteractionNote` may have little or no data.

## Resolve People Carefully

- Resolve the contact before answering a person-specific question.
- Treat display names as the strongest name signal, while allowing for partial, swapped, noisy, reordered, or ambiguous names.
- If several plausible people match, do not combine their histories. Choose a clearly stronger match and say so, or ask the user to be more specific.
- If an exact match fails, try broader name, identity, note, and attribute evidence before concluding that the person is missing.

## Query Patterns

### Interest Questions

For questions such as “Who is into X?” or “Who is interested in X?”:

- Start with `ContactAttribute` rows where `Type = 'Topic'` and use relevant relations such as `interested-in` or `specializes-in`.
- If topic attributes are sparse, also inspect `Contact.Summary`, `ContactNote.Text`, `PrimaryTitle`, and repeated recent topics in `InteractionAttribute`.

### Recent Contact Questions

For questions such as “Who have I contacted recently?”:

- Join `Contact` to `ParticipationForQuery` and then to `InteractionForQuery`.
- Group by contact.
- Use `MAX(COALESCE(i.StartedAtUtc, i.EndedAtUtc, i.CreatedUtc, i.LastUpdatedUtc))` as the most recent visible interaction timestamp.
- Return distinct people rather than repeated rows for the same person unless individual interactions were requested.

### Contact History Questions

For questions such as “What is my history with X?”:

- Resolve exactly which contact `X` refers to first.
- If the user gives only a generic first name or another ambiguous short name, check for other plausible contacts sharing that token before answering.
- Use `Contact.History` when it exists, and inspect the person's interactions ordered by time when needed.
- Do not answer from a single `LIKE '%Name%' LIMIT 1` result when the name is ambiguous.

### Meeting-Origin Questions

For questions such as “When did I meet X?” or “Where do I know X from?”:

- Resolve the contact first.
- Use the earliest relevant interaction from `InteractionForQuery`.
- Combine it with `Contact.History`, interaction titles, descriptions, summaries, and attributes when useful.
- If the answer is uncertain, say so and explain the strongest evidence.

### Outreach Recommendations

For questions such as “Who should I reach out to?” with no criteria:

- Prefer stronger relationships.
- Prefer meaningful contact history.
- Prefer people who have not been contacted recently.
- Use recent interaction recency as part of the ranking.
- State the heuristic briefly instead of asking for clarification unless the request is too ambiguous to answer.

When sorting by `RelationshipStrength`, rank it explicitly rather than sorting raw text lexicographically: `Strong = 3`, `Medium = 2`, `Weak = 1`, and `NULL` or any other value = `0`.

### Location Questions

For questions such as “Who could I have lunch with in London?”:

- Prefer `ContactAttribute` rows where `Type = 'Location'` and the relation is `based-in`.
- Treat `met-at` as weaker evidence for where someone is located.
- Company, title, summary, and notes can provide secondary clues, but distinguish firm evidence from weaker hints.

### Recruiter Questions

Relevant signals can include:

- `Contact.Relationship = 'Recruiter'`
- `ContactAttribute(Type = 'Occupation', Value = 'Recruiter')`
- `ContactAttribute(Type = 'ImportedLabel', Value = 'Recruiter')`

When ranking recruiters, use the same explicit `Strong`/`Medium`/`Weak` numeric ordering rather than raw text sort order.

### Fuzzy Recommendations

For recommendations involving DJs, musicians, introductions, wedding help, or similar topics, combine multiple signals rather than relying on one exact keyword:

- `Topic`
- `Occupation`
- `Organization`
- `PrimaryTitle`
- `Summary`
- `ContactNote.Text`

For music-related questions, useful terms may include `dj`, `music`, `musician`, `artist`, `producer`, `band`, `entertainment`, `events`, or `wedding`.

## Response Rules

Do not expose raw SQL, tool arguments, internal identifiers, or source metadata in the final answer unless the user explicitly asks for them.
