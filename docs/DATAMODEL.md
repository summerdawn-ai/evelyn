# Data Model

## Overview

This document maps Evelyn's current SQLite data model. It is grouped by database file and uses two kinds of relationships:

- **Solid arrows** mean a real database foreign key.
- **Dashed arrows** mean a logical or provenance reference that is resolved in code, not enforced by SQLite.

The active storage layout is:

- `raw.db` for imported source material
- `derived.db` for the queryable relationship graph
- `shared.db` for reusable cache data
- `app.db` for application state

## Conventions

Application-owned IDs in `derived.db` and `shared.db` are stored in SQLite `TEXT` columns and serialized as canonical dashed GUID strings. Foreign keys follow the `<TargetType>Id` naming pattern and use the same textual GUID format as the referenced primary key.

Closed vocabularies that are modeled as enums in code are persisted to SQLite as readable string values rather than numeric ordinals. Raw source IDs keep their provider-native shapes because Evelyn does not own those identifiers.

Derived provenance-bearing rows standardize on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`. Source-backed contacts, identities, and interactions also keep `SourceReference` when conversion needs a stable raw lookup key, and `SourceVersion` when conversion needs a freshness token for incremental upserts.

Rows that carry `CreatedUtc` and `LastUpdatedUtc` use those fields as Evelyn-managed row-lifetime timestamps. EF Core stamps them centrally when derived entities are inserted or updated, and the entity properties use UTC `DateTime` values even though SQLite stores them via its text-based date/time representation.

SQLite text comparisons can be case-sensitive. Queries over names, email addresses, company names, titles, and similar text fields need to take that into account.

## High-Level Diagram

```mermaid
flowchart LR
  subgraph RAW["raw.db"]
    IR["Run"]
    RC["MicrosoftContact"]
    EM["MicrosoftEmail"]
    CE["MicrosoftEvent"]
    LC["LinkedInConnection"]
    LM["LinkedInMessage"]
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

  subgraph APP["app.db"]
    CR["Credential"]
    FG["FederationGrant"]
    FP["FederationPeer"]
  end

  C --> CI
  C --> CN
  C --> CAT
  CI --> P
  I --> P
  I --> IN
  I --> IA

  I -. "SourceReference" .-> EM
  I -. "SourceReference" .-> LM
  I -. "SourceReference" .-> CE

  CI -. "derived from / matched against" .-> RC
  CI -. "derived from / matched against" .-> LC
  C -. "enrichment input" .-> LP
  FG -. "authorizes inbound A2A queries" .-> DERIVED
  FP -. "configures outbound A2A queries" .-> DERIVED
```

### How To Read The Diagram

- Use the **database file containers** to understand storage boundaries.
- Use the **solid arrows** to trace enforced relational structure.
- Use the **dashed arrows** to trace provenance and lookup dependencies.
- Treat this file as the authoritative graph overview; the database project README should link here for the full table catalog.
- `app.db` stores federation configuration and credentials separately from the relationship graph; its federation rows control remote access but do not become relationship-graph data.

## Raw Database

### Table List

| Table | Record | Purpose |
| --- | --- | --- |
| [`Run`](../src/Summerdawn.Evelyn.Database/Raw/Sql/Run.sql) | [`RunRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/RunRecord.cs) | Direct-import run state and provider-specific checkpoint; one row per import invocation |
| [`MicrosoftContact`](../src/Summerdawn.Evelyn.Database/Raw/Sql/MicrosoftContact.sql) | [`MicrosoftContactRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/MicrosoftContactRecord.cs) | Raw Microsoft contacts |
| [`MicrosoftEmail`](../src/Summerdawn.Evelyn.Database/Raw/Sql/MicrosoftEmail.sql) | [`MicrosoftEmailRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/MicrosoftEmailRecord.cs) | Raw email messages, including embedded `ParticipantsJson` |
| [`MicrosoftEvent`](../src/Summerdawn.Evelyn.Database/Raw/Sql/MicrosoftEvent.sql) | [`MicrosoftEventRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/MicrosoftEventRecord.cs) | Raw calendar events, including embedded `AttendeesJson` |
| [`LinkedInConnection`](../src/Summerdawn.Evelyn.Database/Raw/Sql/LinkedInConnection.sql) | [`LinkedInConnectionRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/LinkedInConnectionRecord.cs) | Raw LinkedIn connections |
| [`LinkedInMessage`](../src/Summerdawn.Evelyn.Database/Raw/Sql/LinkedInMessage.sql) | [`LinkedInMessageRecord`](../src/Summerdawn.Evelyn.Database/Raw/Records/LinkedInMessageRecord.cs) | Raw LinkedIn inbox messages |

## Derived Database

### Table List

| Table | Entity | Purpose |
| --- | --- | --- |
| [`Contact`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Contact.sql) | [`ContactEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactEntity.cs) | Derived contact row and rollups |
| [`ContactIdentity`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactIdentity.sql) | [`ContactIdentityEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactIdentityEntity.cs) | Microsoft IDs, LinkedIn URLs, email addresses, interaction participants, interaction mentions, and other identity-level references |
| [`ContactNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactNote.sql) | [`ContactNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactNoteEntity.cs) | Contact-owned prose notes |
| [`ContactAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactAttribute.sql) | [`ContactAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactAttributeEntity.cs) | Contact-level attributes and tags |
| [`Interaction`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Interaction.sql) | [`InteractionEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionEntity.cs) | Derived interactions and workflow state |
| [`Participation`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Participation.sql) | [`ParticipationEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ParticipationEntity.cs) | First-class contact-identity-to-interaction links with provenance |
| [`InteractionNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionNote.sql) | [`InteractionNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionNoteEntity.cs) | Interaction-owned prose notes |
| [`InteractionAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionAttribute.sql) | [`InteractionAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionAttributeEntity.cs) | Interaction-level attributes and tags |

### View List

| View | Purpose |
| --- | --- |
| [`ParticipationForQuery`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ParticipationForQuery.sql) | Query-facing projection that resolves `Participation.ContactIdentityId` through `ContactIdentity.ContactId` and excludes unresolved identities |
| [`InteractionForQuery`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionForQuery.sql) | Query-facing interaction projection that hides `IsConfidential` and `IsIrrelevant` and excludes those rows |

### Common Columns

| Column | SQLite Type | Meaning |
| --- | --- | --- |
| `Id` | `TEXT` | Primary key |
| `SourceMethod` | `TEXT` | Enum stored as string; how Evelyn produced or updated the row |
| `SourceKind` | `TEXT` | Enum stored as string; which provider or pipeline source the row refers to |
| `SourceConfidence` | `REAL` | Optional confidence score |
| `SourceEvidence` | `TEXT` | Optional provenance explanation |
| `SourceReference` | `TEXT` | Stable raw lookup key used to find the same derived row again |
| `SourceVersion` | `TEXT` | Optional freshness token used by deterministic conversion upserts |
| `CreatedUtc` | `TEXT` | Row creation timestamp |
| `LastUpdatedUtc` | `TEXT` | Row update timestamp when present on the table |

#### Source-Tracking Behavior

`SourceReference` is the stable raw lookup key used to find the same derived row again. `SourceVersion` is the optional freshness token that deterministic conversion uses to decide whether an existing row needs to be updated. The two fields have different jobs: the reference identifies the row, while the version tells conversion whether the source basis changed.

Different source types can use those fields differently. Some rows have both fields, some only need `SourceReference`, and some deterministic rows stay unversioned. The behavior is driven by the worker that owns the row, not by one global rule for every table.

### Contact Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `DisplayName` | `TEXT` | Yes | Main contact label |
| `GivenName` | `TEXT` | No | Structured given name |
| `FamilyName` | `TEXT` | No | Structured family name |
| `PrimaryCompany` | `TEXT` | No | Current or most relevant company |
| `PrimaryTitle` | `TEXT` | No | Current or most relevant title |
| `Summary` | `TEXT` | No | Enriched prose summary |
| `History` | `TEXT` | No | Interaction-derived relationship history |
| `Relationship` | `TEXT` | No | Derived relationship category enum |
| `RelationshipStrength` | `TEXT` | No | Derived relationship strength enum (`Weak`, `Medium`, `Strong`) |
| `State` | `TEXT` | Yes | Computed user-facing state derived from worker flags |
| `NeedsEnrichment` | `INTEGER` | Yes | Boolean worker-eligibility flag |
| `LastRollupUtc` | `TEXT` | No | UTC timestamp of the latest completed contact rollup, including a completed no-evidence rollup after attribution; it is also the current snapshot watermark for candidate-event re-attribution; null means never rolled up |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `SourceReference`, `SourceVersion`, `CreatedUtc`, and `LastUpdatedUtc`.

### Contact Identity Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | No | FK to `Contact(Id)`; null means the identity has not yet been assigned to a contact |
| `DisplayName` | `TEXT` | No | Human-readable label for the identity |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | No | Normalized identity payload when the source provides one; null is allowed for value-less interaction participants |
| `SourceCreatedUtc` | `TEXT` | No | When this identity was created in the source system, not row lifetime |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `SourceReference`, `SourceVersion`, `CreatedUtc`, and `LastUpdatedUtc`.

This table stores the concrete identities that can point at a person, such as an Microsoft contact ID, a LinkedIn profile URL, an email address, an interaction-participant identity, or an interaction mention. Multiple identities can later resolve to the same contact.

Interaction participants are stored as their own identity type instead of reusing imported contact email identities. That keeps interaction-era display names durable even when a source contact later changes or drops an email address, and it lets multiple participant-era names coexist on the same email address.

An unresolved identity is simply one whose `ContactId` is `NULL`. That nullable foreign key is the deduplication queue condition; there is no separate worker flag on the row.

### Contact Note Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Text` | `TEXT` | Yes | Note body |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Contact Attribute Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `ContactId` | `TEXT` | Yes | FK to `Contact(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | Yes | Canonical fact value |
| `Relation` | `TEXT` | No | Open normalized relation vocabulary |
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

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `SourceReference`, `SourceVersion`, `CreatedUtc`, and `LastUpdatedUtc`.

`SourceKind` together with `SourceReference` identifies which raw source rows enrichment should reload later.

#### Interaction For Query View

`InteractionForQuery` exposes the query-safe subset of `Interaction`: it keeps the interaction row shape, omits `IsConfidential` and `IsIrrelevant`, and filters out rows where either flag is set.

### Participation Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `ContactIdentityId` | `TEXT` | Yes | FK to `ContactIdentity(Id)` |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

#### Participation For Query View

`ParticipationForQuery` exposes the query-safe participation link between contacts and interactions.

`Participation` is the canonical stored link. When a query needs the resolved contact owner, it should use the `ParticipationForQuery` view, which joins through `ContactIdentity` and filters out identities whose `ContactId` is still null.

### Interaction Note Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Text` | `TEXT` | Yes | Note body |

In addition, the following common columns are also defined: `Id`, `SourceMethod`, `SourceKind`, `SourceConfidence`, `SourceEvidence`, `CreatedUtc`, and `LastUpdatedUtc`.

### Interaction Attribute Table

#### Table-Specific Columns

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `InteractionId` | `TEXT` | Yes | FK to `Interaction(Id)` |
| `Type` | `TEXT` | Yes | Enum stored as string |
| `Value` | `TEXT` | Yes | Canonical fact value |
| `Relation` | `TEXT` | No | Open normalized relation vocabulary |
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

## Application Database

`app.db` stores application state. It is intentionally separate from `derived.db`, so credentials and other non-relationship data do not become queryable relationship-graph data.

### Table List

| Table | Entity | Purpose |
| --- | --- | --- |
| [`Credential`](../src/Summerdawn.Evelyn.Database/App/Sql/Credential.sql) | [`CredentialEntity`](../src/Summerdawn.Evelyn.Database/App/Entities/CredentialEntity.cs) | Saved external credential with its payload format and protection method |
| [`FederationGrant`](../src/Summerdawn.Evelyn.Database/App/Sql/FederationGrant.sql) | [`FederationGrantEntity`](../src/Summerdawn.Evelyn.Database/App/Entities/FederationGrantEntity.cs) | Inbound sharing grant for a remote caller, including its API key and plain-language policy |
| [`FederationPeer`](../src/Summerdawn.Evelyn.Database/App/Sql/FederationPeer.sql) | [`FederationPeerEntity`](../src/Summerdawn.Evelyn.Database/App/Entities/FederationPeerEntity.cs) | Configured remote Evelyn peer, including its A2A endpoint, API key, and last known caller policy |

### Credential Table

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `Id` | `TEXT` | Yes | Application-owned primary key |
| `Category` | `TEXT` | Yes | Owner category enum |
| `Key` | `TEXT` | Yes | Configured owner name |
| `Type` | `TEXT` | Yes | Payload format enum |
| `StorageMethod` | `TEXT` | Yes | Protection method enum |
| `Value` | `BLOB` | Yes | Serialized payload, protected bytes, or an OS secret-store reference |
| `CreatedUtc` | `TEXT` | Yes | Row creation timestamp |
| `LastUpdatedUtc` | `TEXT` | Yes | Row update timestamp |

`Category` and `Key` together are unique.

### Federation Grant Table

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `Id` | `TEXT` | Yes | Application-owned primary key |
| `Name` | `TEXT` | Yes | Friendly name for the remote caller; unique case-insensitively |
| `ApiKey` | `TEXT` | Yes | Generated credential presented by the remote caller; unique |
| `PolicyText` | `TEXT` | Yes | Plain-language boundary for the caller's read-only access |
| `CreatedUtc` | `TEXT` | Yes | Row creation timestamp |
| `LastUpdatedUtc` | `TEXT` | Yes | Row update timestamp |

### Federation Peer Table

| Column | SQLite Type | Required | Notes |
| --- | --- | --- | --- |
| `Id` | `TEXT` | Yes | Application-owned primary key |
| `Name` | `TEXT` | Yes | Friendly name used by `ask_another_agent`; unique case-insensitively |
| `ApiKey` | `TEXT` | Yes | Credential presented to the remote peer |
| `EndpointUrl` | `TEXT` | Yes | Remote federation A2A base URL |
| `PolicyText` | `TEXT` | No | Last policy returned by the peer's authenticated `/policy` endpoint |
| `CreatedUtc` | `TEXT` | Yes | Row creation timestamp |
| `LastUpdatedUtc` | `TEXT` | Yes | Row update timestamp |
