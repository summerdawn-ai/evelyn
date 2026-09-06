# Summerdawn.Evelyn.Database

SQLite persistence layer for Evelyn, containing the raw import repository, the EF Core models for the derived and shared databases, and the shared manifest-driven helpers used to create schemas, apply migrations, and run read-only SQL.

## Overview

Evelyn currently uses four local SQLite databases:

| File | Purpose |
|---|---|
| `raw.db` | Imported Microsoft and LinkedIn source material |
| `derived.db` | Contacts, contact identities, interactions, participations, attributes, and workflow state |
| `shared.db` | Shared cache data, currently public LinkedIn profile payloads |
| `management.db` | Sharing metadata: approved share grants and known external peer agents |

The raw database uses a lightweight record/repository boundary (`IEvelynRawRepository` / `SqliteEvelynRawRepository`) because raw import storage and conversion-time lookup fit that shape better than an EF Core entity graph. The derived, shared, and management databases are exposed through EF Core `DbContext` types (`EvelynDerivedDbContext`, `EvelynSharedDbContext`, `EvelynManagementDbContext`), with a shared base (`EvelynDbContextBase`) providing manifest-driven schema creation, migration execution, read-only SQL helpers, UTC audit timestamps, and string-backed enum persistence.

For the full table and relationship catalog, see [docs/DATAMODEL.md](../../docs/DATAMODEL.md).

### Project Structure

```text
Summerdawn.Evelyn.Database/
├── Raw/
│   ├── Records/  # raw record types
│   └── Sql/      # manifest-driven raw schema SQL
├── Derived/     # EF Core derived entities, DbContext, and source SQL files
├── Shared/     # EF Core shared-cache entities, DbContext, and source SQL files
└── Management/ # EF Core sharing-metadata entities, DbContext, and source SQL files
```

### Key Technologies

- **.NET 10** — target framework
- **Microsoft.EntityFrameworkCore** — EF Core runtime for the derived and shared models
- **Microsoft.EntityFrameworkCore.Sqlite** — EF Core SQLite provider
- **Microsoft.Data.Sqlite** — raw SQLite access and low-level connection handling

## Repositories

### Raw Storage

The raw database uses `IEvelynRawRepository` and `SqliteEvelynRawRepository` because raw import storage and conversion-time lookup still fit a lightweight record/repository boundary better than an EF Core entity graph.

It owns:

- raw import storage
- targeted raw lookup methods used by convert and enrich
- per-source raw loaders such as `LoadContactsAsync`, `LoadLinkedInConnectionsAsync`, `LoadEmailMessagesAsync`, `LoadLinkedInMessagesAsync`, and `LoadCalendarEventsAsync`

Email-message participants and calendar-event attendees are stored on their parent raw rows as `ParticipantsJson` and `AttendeesJson` payloads rather than as separate raw child tables.

### Derived Model

`EvelynDerivedDbContext` exposes the queryable relationship graph in `derived.db` through EF Core.

It owns:

- `Contact`
- `ContactIdentity`
- `ContactNote`
- `ContactAttribute`
- `Interaction`
- `InteractionForQuery` (view)
- `Participation`
- `ParticipationForQuery` (view)
- `InteractionNote`
- `InteractionAttribute`

Participations are stored canonically against `ContactIdentity`, not directly against `Contact`. Query-facing reads that need a resolved `ContactId` can use the `ParticipationForQuery` view, which joins through `ContactIdentity` and excludes unresolved identities. Query-facing interaction reads that should hide confidential or irrelevant rows can use the `InteractionForQuery` view.

The current global identity-type preference order is `MicrosoftContactId`, `LinkedInProfileUrl`, `EmailAddress`, `InteractionParticipant`, then `InteractionMention`. Interaction participants are separate identities so historical participant names remain stable even when imported source-contact identities later change.

### Shared Model

`EvelynSharedDbContext` exposes the cache-backed shared database in `shared.db` through EF Core.

It currently owns:

- `LinkedInProfile`

### Management Model

`EvelynManagementDbContext` exposes the sharing-metadata database in `management.db` through EF Core.

It currently owns:

- `ShareGrant` — one approved share per external caller, with its friendly name, API key, human-readable policy text, and the comma-separated allowlist of derived tables the share may read. The allowlist names physical tables, because a query that reads a view also reads the tables behind it
- `ExternalPeer` — one known external agent per row, with its friendly name, API key, A2A endpoint URL, and the last known policy that peer granted

Sharing metadata is kept out of `derived.db` so credentials and grants never sit next to the personal data they protect.

### Shared Helpers

`EvelynDbContextBase` provides manifest-driven schema creation, migration execution, and read-only SQL helpers for the EF Core databases. The read-only query helper can also report every table a compiled query opens, which lets callers such as the restricted share tool enforce a table allowlist through the engine rather than through statement text.

It also centralizes EF-managed audit timestamps so entities implementing the audit interfaces receive UTC `CreatedUtc` and `LastUpdatedUtc` values during `SaveChanges`.

Those audit properties are modeled as `DateTime` in C#, while SQLite continues to store them in its normal text-compatible date/time representation through EF Core's SQLite mapping.

It also configures all enum properties in the EF model to persist as string values, so SQLite stores readable values such as `Date`, `Permanent`, and `ImportedNote` rather than numeric ordinals.

Application-owned IDs in the derived and shared databases are stored in SQLite `TEXT` columns and serialized as canonical dashed GUID strings.

Derived provenance-bearing tables standardize on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`. Source-backed contacts, identities, and interactions also use `SourceReference` as the stable source lookup key and optional `SourceVersion` as the deterministic-conversion freshness marker.

`ManifestSqlRunner` contains the shared embedded-resource execution logic.

`SqliteManifestRepository` provides the same manifest-driven behavior for the raw SQLite repository.

## Configuration

The database project itself does not own user-facing configuration. The host projects supply database paths and connection setup through their own options, and this library resolves the embedded SQL manifests from the project namespace.

## Development

### Raw Tables

1. Add a `.sql` file under `Raw\Sql\`.
2. Add or update the matching raw record type under `Raw\Records\`.
3. Update `Raw\schema.json`.
4. Update `Raw\migrations.json` only when you are explicitly asked to add a production migration.

### Derived Tables

1. Add a `.sql` file under `Derived\Sql\`.
2. Add or update the matching entity type under `Derived\Entities\`.
3. Expose the set on `EvelynDerivedDbContext`.
4. Update `Derived\schema.json`.
5. Update `Derived\migrations.json` only when you are explicitly asked to add a production migration.

### Shared Tables

1. Add a `.sql` file under `Shared\Sql\`.
2. Add or update the matching entity type under `Shared\Entities\`.
3. Expose the set on `EvelynSharedDbContext`.
4. Update `Shared\schema.json`.
5. Update `Shared\migrations.json` only when you are explicitly asked to add a production migration.

### Management Tables

1. Add a `.sql` file under `Management\Sql\`.
2. Add or update the matching entity type under `Management\Entities\`.
3. Expose the set on `EvelynManagementDbContext`.
4. Update `Management\schema.json`.
5. Update `Management\migrations.json` only when you are explicitly asked to add a production migration.
