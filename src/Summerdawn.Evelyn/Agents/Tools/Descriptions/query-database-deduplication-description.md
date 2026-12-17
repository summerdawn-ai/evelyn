Query the derived SQLite database for evidence needed to deduplicate one unresolved identity. This capability is for narrow internal pipeline work, not for answering a user's relationship question.

## Query and Results

The `query` parameter must contain exactly one valid SQLite `SELECT` statement, or one CTE that ends in `SELECT`. The result is a JSON array of row objects. Query in small steps, begin broadly with `LIMIT 5`, and qualify every column in joins.

If a query fails with an error, it is likely that the syntax was incorrect, and you should verify the query against the schema below and try again.

## Queryable Tables

- `Contact(Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, State, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactIdentity(Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `ContactAttribute(Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `ContactNote(Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `Interaction(Id, Type, Title, Description, Summary, IsConfidential, IsIrrelevant, StartedAtUtc, EndedAtUtc, State, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)`
- `Participation(Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionAttribute(Id, InteractionId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`
- `InteractionNote(Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)`

`ContactIdentity.ContactId` is nullable for unresolved identities. `ContactAttribute.ContactId` and `ContactNote.ContactId` point to contacts. `InteractionAttribute.InteractionId` and `InteractionNote.InteractionId` point to interactions.

`Participation.ContactIdentityId` links to `ContactIdentity.Id`; use `Participation.InteractionId` to find the interaction. To get a contact id from source rows, join `ContactIdentity` and read `ContactIdentity.ContactId`. Source `Participation` has no `ContactId` column.

## Query Guidance

- Search names, email addresses, company names, titles, notes, and attributes with explicit case-insensitive comparisons.
- Start broadly with a small limit, then narrow the search and qualify every column in joins.
- If a query returns no candidate, relax one constraint at a time.

## Deduplication Guidance

- For the candidate identity, join source `Participation` to `ContactIdentity` using `ContactIdentity.Id = Participation.ContactIdentityId`; filter by the candidate identity and use `ContactIdentity.ContactId` when a contact id is needed.
- Never reference `p.ContactId` when `p` aliases source `Participation`; that column does not exist.
- Start with candidate names and identities, then validate the candidate contact against interaction dates.
- Exclude contact IDs already attached in the supplied evidence.
- Inspect `ContactNote` and `ContactAttribute` when names have alternate spellings or other identifying clues.
