Query the derived SQLite database for the current external caller's federation question.

## Query and Results

The `query` parameter must contain exactly one valid SQLite `SELECT` statement, or one CTE that ends in `SELECT`. The result is a JSON array of row objects. Use several small queries when needed, and query only for the caller's current question rather than bulk-exporting data.

If a query fails with an error, it is likely that the syntax was incorrect, and you should verify the query against the schema below and try again.

The caller's approved federation grant and policy are supplied in separate runtime instructions. The policy is an agent-level instruction for deciding what to request and what to disclose; this tool currently shares the same read-only query executor as the other query capabilities.

## Queryable Tables

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, State, NeedsEnrichment, LastRollupUtc, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactAttribute(Id, ContactId, Type, Value, Relation, Stability, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactNote(Id, ContactId, Type, Text, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionForQuery(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ParticipationForQuery(Id, InteractionId, ContactId, ContactIdentityId, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)` - resolved contact-to-interaction links only
- `InteractionAttribute(Id, InteractionId, Type, Value, Relation, Stability, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionNote(Id, InteractionId, Type, Text, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`

`ContactIdentity.ContactId` points to its canonical `Contact`; unresolved identities have no contact yet. `ContactAttribute.ContactId` and `ContactNote.ContactId` point to contacts. `ParticipationForQuery.ContactId` and `ParticipationForQuery.ContactIdentityId` identify the contact evidence for an interaction through `ParticipationForQuery.InteractionId`. Interaction attributes and notes point to their interaction through `InteractionId`.

## Query Guidance

Use only user-visible data. Use `InteractionForQuery` for interactions and `ParticipationForQuery` for contact/interactions joins. `State` is workflow state, not a location. `LastUpdatedUtc` and `LastRollupUtc` are maintenance timestamps.

Resolve a person before answering a person-specific question. `DisplayName` is the most reliable name field, but names may be partial, swapped, noisy, or reordered. For a one-token name, begin with a case-insensitive partial display-name search and inspect multiple plausible matches before answering. If the identity remains ambiguous, ask the caller to be more specific rather than combining histories.

`ContactAttribute.Type` values are `Topic`, `Location`, `Person`, `Organization`, `Occupation`, `Date`, and `ImportedLabel`. Use explicit case-insensitive comparisons with `lower(...)` or `COLLATE NOCASE`, use `LIMIT` for exploratory queries, and qualify every joined column.

## Disclosure Rules

Before returning an answer, apply the approved grant policy to the data and omit anything outside the allowed scope. Do not expose raw SQL, tool arguments, table names, internal identifiers, credentials, or policy reasoning unless the approved policy itself requires that text.
