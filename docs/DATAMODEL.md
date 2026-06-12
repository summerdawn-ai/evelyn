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

- Application-owned IDs in `derived.db` and `shared.db` are stored in SQLite `TEXT` columns and serialized as canonical dashed GUID strings.
- Foreign keys follow the `<TargetType>Id` naming pattern and use the same textual GUID format as the referenced primary key.
- Closed vocabularies that are modeled as enums in code are persisted to SQLite as readable string values rather than numeric ordinals.
- Derived provenance-bearing rows standardize on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`; `Interaction` additionally keeps `SourceReference`.
- Raw source IDs keep their provider-native shapes because Evelyn does not own those identifiers.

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

## Table Catalog

### raw.db

| Table | Record | Purpose |
|---|---|---|
| [`import_runs`](../src/Summerdawn.Evelyn.Database/Raw/sql/import_runs.sql) | [`RawEnrichmentSnapshot`](../src/Summerdawn.Evelyn.Database/Raw/RawEnrichmentSnapshot.cs) | Import run metadata |
| [`contacts`](../src/Summerdawn.Evelyn.Database/Raw/sql/contacts.sql) | [`RawContactRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawContactRecord.cs) | Raw Outlook contacts |
| [`email_messages`](../src/Summerdawn.Evelyn.Database/Raw/sql/email_messages.sql) | [`RawEmailMessageRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawEmailMessageRecord.cs) | Raw email messages |
| [`email_participants`](../src/Summerdawn.Evelyn.Database/Raw/sql/email_participants.sql) | [`RawEmailParticipantRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawEmailParticipantRecord.cs) | Email recipients and other participants |
| [`calendar_events`](../src/Summerdawn.Evelyn.Database/Raw/sql/calendar_events.sql) | [`RawCalendarEventRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawCalendarEventRecord.cs) | Raw calendar events |
| [`calendar_attendees`](../src/Summerdawn.Evelyn.Database/Raw/sql/calendar_attendees.sql) | [`RawCalendarAttendeeRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawCalendarAttendeeRecord.cs) | Calendar event attendees |
| [`linkedin_connections`](../src/Summerdawn.Evelyn.Database/Raw/sql/linkedin_connections.sql) | [`RawLinkedInConnectionRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawLinkedInConnectionRecord.cs) | Raw LinkedIn connections |
| [`linkedin_messages`](../src/Summerdawn.Evelyn.Database/Raw/sql/linkedin_messages.sql) | [`RawLinkedInMessageRecord`](../src/Summerdawn.Evelyn.Database/Raw/RawLinkedInMessageRecord.cs) | Raw LinkedIn inbox messages |

### derived.db

| Table | Entity | Purpose |
|---|---|---|
| [`Contact`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Contact.sql) | [`ContactEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactEntity.cs) | Derived contact row and rollups |
| [`ContactIdentity`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactIdentity.sql) | [`ContactIdentityEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactIdentityEntity.cs) | Email addresses, profile URLs, and other identities |
| [`ContactNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactNote.sql) | [`ContactNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactNoteEntity.cs) | Contact-owned prose notes |
| [`ContactAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/ContactAttribute.sql) | [`ContactAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ContactAttributeEntity.cs) | Contact-level attributes and tags |
| [`Interaction`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Interaction.sql) | [`InteractionEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionEntity.cs) | Derived interactions and workflow state |
| [`Participation`](../src/Summerdawn.Evelyn.Database/Derived/Sql/Participation.sql) | [`ParticipationEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/ParticipationEntity.cs) | First-class contact-to-interaction links with provenance |
| [`InteractionNote`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionNote.sql) | [`InteractionNoteEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionNoteEntity.cs) | Interaction-owned prose notes |
| [`InteractionAttribute`](../src/Summerdawn.Evelyn.Database/Derived/Sql/InteractionAttribute.sql) | [`InteractionAttributeEntity`](../src/Summerdawn.Evelyn.Database/Derived/Entities/InteractionAttributeEntity.cs) | Interaction-level attributes and tags |

Rows that carry `CreatedUtc` and `LastUpdatedUtc` use those fields as Evelyn-managed row-lifetime timestamps. EF Core stamps them centrally when derived entities are inserted or updated, and the entity properties use UTC `DateTime` values even though SQLite stores them via its text-based date/time representation.

### shared.db

| Table | Entity | Purpose |
|---|---|---|
| [`LinkedInProfile`](../src/Summerdawn.Evelyn.Database/Shared/Sql/LinkedInProfile.sql) | [`LinkedInProfileEntity`](../src/Summerdawn.Evelyn.Database/Shared/Entities/LinkedInProfileEntity.cs) | Cached public LinkedIn profile payloads |

## Relationship Notes

- `ContactIdentity.ContactId -> Contact.Id`
- `ContactNote.ContactId -> Contact.Id`
- `ContactAttribute.ContactId -> Contact.Id`
- `Participation.ContactId -> Contact.Id`
- `Participation.InteractionId -> Interaction.Id`
- `InteractionNote.InteractionId -> Interaction.Id`
- `InteractionAttribute.InteractionId -> Interaction.Id`
- `email_participants.message_id -> email_messages.message_id`
- `calendar_attendees.event_id -> calendar_events.event_id`

The following are not foreign keys, but they are still important for documentation:

- `Interaction.SourceKind` and `Interaction.SourceReference` together identify which raw source rows enrichment should reload later.
- `ContactIdentity` is derived from raw Outlook contacts and raw LinkedIn connections, but the match is made in code.
- `LinkedInProfile` is a shared cache lookup used during contact enrichment; it is not linked by FK from `derived.db`.

## How To Read The Diagram

- Use the **database file containers** to understand storage boundaries.
- Use the **solid arrows** to trace enforced relational structure.
- Use the **dashed arrows** to trace provenance and lookup dependencies.
- Treat this file as the authoritative graph overview; the database project README should link here for the full table catalog.
