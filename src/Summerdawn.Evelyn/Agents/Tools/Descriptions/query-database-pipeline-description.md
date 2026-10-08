Query the derived SQLite database for evidence needed by a pipeline decision. This capability is for narrow, internal pipeline work such as contact deduplication and first-meeting attribution, not for answering a user's relationship question.

The `query` parameter must contain exactly one valid SQLite `SELECT` statement, or one CTE that ends in `SELECT`. The result is a JSON array of row objects. Query in small steps, begin broadly with `LIMIT 5`, and qualify every column in joins.

If a query fails with an error, it is likely that the syntax was incorrect, and you should verify the query against the schema below and try again.

## Tables

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, State, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactAttribute(Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactNote(Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `Interaction(Id, Type, Title, Description, Summary, IsConfidential, IsIrrelevant, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `Participation(Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionForQuery(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)`
- `ParticipationForQuery(Id, InteractionId, ContactId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionAttribute(Id, InteractionId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionNote(Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`

`ContactIdentity.ContactId` is nullable for unresolved identities. `ContactAttribute.ContactId` and `ContactNote.ContactId` point to contacts. `InteractionAttribute.InteractionId` and `InteractionNote.InteractionId` point to interactions.

`Participation.ContactIdentityId` links an identity to an interaction through `Participation.InteractionId`. Use those two columns together when validating identity evidence. `ParticipationForQuery` joins participation through `ContactIdentity` to expose a resolved `ContactId` and excludes unresolved identities, so use the base `Participation` table for deduplication evidence and the query view for resolved interaction evidence.

## Query Guidance

- Search names, email addresses, company names, titles, notes, and attributes with explicit case-insensitive comparisons.
- Start broadly with a small limit, then narrow the search and qualify every column in joins.
- If a query returns no candidate, relax one constraint at a time.

Do not expose raw SQL or database errors in the pipeline's structured JSON response.

## Deduplication Guidance

- Use the base `Participation` table when validating timeline overlap for unresolved identities; do not use `ParticipationForQuery`, because it excludes identities whose `ContactId` is still null.
- Start with candidate names and identities, then validate the candidate contact against interaction dates.
- Exclude contact IDs already attached in the supplied evidence.
- Inspect `ContactNote` and `ContactAttribute` when names have alternate spellings or other identifying clues.

## Attribution Guidance

- Use `InteractionForQuery` for candidate event evidence; it excludes confidential and irrelevant interactions.
- The pipeline supplies the candidate event window and deterministic guardrails.
- Query only when additional event, participant, note, or attribute detail is needed to choose one plausible event or abstain.
