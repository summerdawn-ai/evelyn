# Data Model

## Overview

This document maps Evelyn's current SQLite data model. It is grouped by database file and uses two kinds of relationships:

- **Solid arrows** mean a real database foreign key.
- **Dashed arrows** mean a logical or provenance reference that is resolved in code, not enforced by SQLite.

The active storage layout is:

- `raw.db` for imported source material
- `derived.db` for the queryable relationship graph
- `shared.db` for reusable cache data

## Conventions

Application-owned IDs in `derived.db` and `shared.db` are stored in SQLite `TEXT` columns and serialized as canonical dashed GUID strings. Foreign keys follow the `<TargetType>Id` naming pattern and use the same textual GUID format as the referenced primary key.

Closed vocabularies that are modeled as enums in code are persisted to SQLite as readable string values rather than numeric ordinals. Raw source IDs keep their provider-native shapes because Evelyn does not own those identifiers.

Derived provenance-bearing rows standardize on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`. `Interaction` additionally keeps `SourceReference` because it must point back to the raw conversation or event that produced the row.

Rows that carry `CreatedUtc` and `LastUpdatedUtc` use those fields as Evelyn-managed row-lifetime timestamps. EF Core stamps them centrally when derived entities are inserted or updated, and the entity properties use UTC `DateTime` values even though SQLite stores them via its text-based date/time representation.

## High-Level Diagram

```mermaid
flowchart LR
  subgraph RAW["raw.db"]
    IR["import_runs"]
    RC["contacts"]
    EM["email_messages"]
    EP["email_participants"]
    CE["calendar_events"]
    CA["calendar_attendees"]
    LC["linkedin_connections"]
    LM["linkedin_messages"]
  end

  subgraph DERIVED["derived.db"]
    C["Contact"]
    CI["ContactIdentity"]
    CN["ContactNote"]
    CAT["ContactAttribute"]
    I["Interaction"]
    P["Participation"]
    IN["InteractionNote"]
    IA["InteractionAttribute"]
  end

  subgraph SHARED["shared.db"]
    LP["LinkedInProfile"]
  end

  EM --> EP
  CE --> CA

  C --> CI
  C --> CN
  C --> CAT
  C --> P
  I --> P
  I --> IN
  I --> IA

  I -. "SourceReference" .-> EM
  I -. "SourceReference" .-> LM
  I -. "SourceReference" .-> CE

  CI -. "derived from / matched against" .-> RC
  CI -. "derived from / matched against" .-> LC
  C -. "enrichment input" .-> LP
```

### How To Read The Diagram

- Use the **database file containers** to understand storage boundaries.
- Use the **solid arrows** to trace enforced relational structure.
- Use the **dashed arrows** to trace provenance and lookup dependencies.
- Treat this file as the authoritative graph overview; the database project README should link here for the full table catalog.

## Raw Database

### Table List

| Table | Record | Purpose |
| --- | --- | --- |
| [`import_runs`](../src/Summerdawn.Evelyn.Database/Raw/sql/import_runs.sql) | [`RawEnrichmentSnapshot`](../src/Summerdawn.Evelyn.Database/Raw/RawEnrichmentSnapshot.cs) | Import run metadata |
| [`contacts`](../src/Summerdawn.Evelyn.Database/Raw/sql/contacts.sql) | [`RawContactRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawContactRecord.cs) | Raw Outlook contacts |
| [`email_messages`](../src/Summerdawn.Evelyn.Database/Raw/sql/email_messages.sql) | [`RawEmailMessageRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawEmailMessageRecord.cs) | Raw email messages |
| [`email_participants`](../src/Summerdawn.Evelyn.Database/Raw/sql/email_participants.sql) | [`RawEmailParticipantRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawEmailParticipantRecord.cs) | Email recipients and other participants |
| [`calendar_events`](../src/Summerdawn.Evelyn.Database/Raw/sql/calendar_events.sql) | [`RawCalendarEventRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawCalendarEventRecord.cs) | Raw calendar events |
| [`calendar_attendees`](../src/Summerdawn.Evelyn.Database/Raw/sql/calendar_attendees.sql) | [`RawCalendarAttendeeRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawCalendarAttendeeRecord.cs) | Calendar event attendees |
| [`linkedin_connections`](../src/Summerdawn.Evelyn.Database/Raw/sql/linkedin_connections.sql) | [`RawLinkedInConnectionRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawLinkedInConnectionRecord.cs) | Raw LinkedIn connections |
| [`linkedin_messages`](../src/Summerdawn.Evelyn.Database/Raw/sql/linkedin_messages.sql) | [`RawLinkedInMessageRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawLinkedInMessageRecord.cs) | Raw LinkedIn inbox messages |

## Derived Database

### Table List

| Table | Entity | Purpose |
| --- | --- | --- |
| [`Contact`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Contact.sql) | [`ContactEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactEntity.cs) | Derived contact row and rollups |
| [`ContactIdentity`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactIdentity.sql) | [`ContactIdentityEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactIdentityEntity.cs) | Email addresses, profile URLs, and other identities |
| [`ContactNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactNote.sql) | [`ContactNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactNoteEntity.cs) | Contact-owned prose notes |
| [`ContactAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactAttribute.sql) | [`ContactAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactAttributeEntity.cs) | Contact-level attributes and tags |
| [`Interaction`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Interaction.sql) | [`InteractionEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionEntity.cs) | Derived interactions and workflow state |
| [`Participation`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Participation.sql) | [`ParticipationEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ParticipationEntity.cs) | First-class contact-to-interaction links with provenance |
| [`InteractionNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionNote.sql) | [`InteractionNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionNoteEntity.cs) | Interaction-owned prose notes |
| [`InteractionAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionAttribute.sql) | [`InteractionAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionAttributeEntity.cs) | Interaction-level attributes and tags |

### Common Columns

| Column | SQLite Type | Meaning |
| --- | --- | --- |
| `Id` | `TEXT` | Primary key |
| `SourceMethod` | `TEXT` | Enum stored as string; how the row was produced |
| `SourceKind` | `TEXT` | Enum stored as string; what source or pipeline source produced the row |
| `SourceConfidence` | `REAL` | Optional confidence score |
| `SourceEvidence` | `TEXT` | Optional provenance explanation |
| `CreatedUtc` | `TEXT` | Row creation timestamp |
| `LastUpdatedUtc` | `TEXT` | Row update timestamp when present on the table |

### Contact Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `DisplayName` | `TEXT` | Yes | Main contact label |
| `GivenName` | `TEXT` | No | Structured given name |
| `FamilyName` | `TEXT` | No | Structured family name |
| `PrimaryCompany` | `TEXT` | No | Current or most relevant company |
| `PrimaryTitle` | `TEXT` | No | Current or most relevant title |
| `StrengthScore` | `REAL` | No | Derived relationship score |
| `StrengthLabel` | `TEXT` | No | Derived relationship label |
| `Summary` | `TEXT` | No | Enriched prose summary |
| `State` | `TEXT` | Yes | Computed user-facing state derived from worker flags |
| `NeedsEnrichment` | `INTEGER` | Yes | Boolean worker-eligibility flag |
| `NeedsDeduplication` | `INTEGER` | Yes | Boolean worker-eligibility flag |
| `NeedsRollup` | `INTEGER` | Yes | Boolean worker-eligibility flag |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Contact Identity Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | Yes | Normalized identity payload |
| `IsPrimary` | `INTEGER` | Yes | Boolean flag |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, and `CreatedUtc`.

This table is derived from raw Outlook contacts and raw LinkedIn connections, but the matching and projection logic lives in code rather than in a database foreign key.

### Contact Note Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Text` | `TEXT` | Yes | Note body |
| `ObservedUtc` | `TEXT` | No | When the note content was observed |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Contact Attribute Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | Yes | Canonical fact value |
| `Relation` | `TEXT` | No | Open normalized relation vocabulary |
| `ObservedUtc` | `TEXT` | No | When the fact was observed |
| `Stability` | `TEXT` | Yes | Enum stored as string |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Interaction Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Title` | `TEXT` | No | Short interaction label |
| `Description` | `TEXT` | No | Deterministic description |
| `Summary` | `TEXT` | No | Enriched prose summary |
| `IsConfidential` | `INTEGER` | Yes | Boolean flag |
| `IsIrrelevant` | `INTEGER` | Yes | Boolean flag |
| `StartedAtUtc` | `TEXT` | No | Source start timestamp |
| `EndedAtUtc` | `TEXT` | No | Source end timestamp |
| `State` | `TEXT` | Yes | Computed user-facing state derived from worker flags |
| `NeedsEnrichment` | `INTEGER` | Yes | Boolean worker-eligibility flag |
| `SourceReference` | `TEXT` | Yes | Raw-source reference payload |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

`SourceKind` together with `SourceReference` identifies which raw source rows enrichment should reload later.

### Participation Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Interaction Note Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Text` | `TEXT` | Yes | Note body |
| `ObservedUtc` | `TEXT` | No | When the note content was observed |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Interaction Attribute Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | Yes | Canonical fact value |
| `Relation` | `TEXT` | No | Open normalized relation vocabulary |
| `ObservedUtc` | `TEXT` | No | When the fact was observed |
| `Stability` | `TEXT` | Yes | Enum stored as string |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

## Shared Database

### Table List

| Table | Entity | Purpose |
| --- | --- | --- |
| [`LinkedInProfile`](../src/Summerdawn.Evelyn.Database/Shared/Sql/LinkedInProfile.sql) | [`LinkedInProfileEntity`](../src/Summerdawn.Evelyn.Database/Shared/Entities/LinkedInProfileEntity.cs) | Cached public LinkedIn profile payloads |

### LinkedIn Profile Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `Id` | `TEXT` | Yes | Primary key |
| `LinkedInProfileUrl` | `TEXT` | Yes | Cache lookup key |
| `SourceKind` | `TEXT` | Yes | Provider identifier |
| `ProfileJson` | `TEXT` | Yes | Normalized cached profile JSON; may be the JSON literal `null` |
| `RawResponseJson` | `TEXT` | Yes | Raw provider response JSON |

This table is a shared cache lookup used during contact enrichment; it is not linked by foreign key from `derived.db`.
