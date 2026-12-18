Query the derived SQLite database for candidate evidence needed by the contact-attribution decision. Use this capability only to inspect the supplied contact and candidate calendar-event window.

## Query and Results

The `query` parameter must contain exactly one valid SQLite `SELECT` statement, or one CTE that ends in `SELECT`. The result is a JSON array of row objects. Query in small steps, begin broadly with `LIMIT 5`, and qualify every column in joins.

If a query fails with an error, it is likely that the syntax was incorrect, and you should verify the query against the schema below and try again.

## Queryable Tables

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, State, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactAttribute(Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactNote(Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionForQuery(Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)`
- `ParticipationForQuery(Id, InteractionId, ContactId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionAttribute(Id, InteractionId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionNote(Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`

## Query Guidance

- The pipeline supplies the contact, candidate event window, and deterministic guardrails. Restrict event queries to that window.
- Query only when additional event, participant, note, or attribute detail is needed to choose one plausible event or abstain.
- Do not use raw source tables to bypass the visibility filters applied by the `ForQuery` views.
