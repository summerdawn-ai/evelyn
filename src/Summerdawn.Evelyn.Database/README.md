# Summerdawn.Evelyn.Database

SQLite persistence layer for Evelyn, containing the raw import repository, EF Core models for the derived and application databases, and manifest-driven helpers used to create schemas, apply migrations, and run read-only SQL.

## Overview

Evelyn currently uses three local SQLite databases:

| File | Purpose |
|---|---|
| `raw.db` | Imported Microsoft and LinkedIn source material, plus import and cleanup history |
| `derived.db` | Contacts, contact identities, interactions, participations, attributes, workflow state, and conversion and refinement history |
| `app.db` | Application state, including credentials, federation grants, and known federation peer agents |

The raw database uses separate repositories for imports, reads, and cleanup. The derived and application databases are exposed through EF Core `DbContext` types (`EvelynDerivedDbContext`, `EvelynAppDbContext`), with a shared base (`EvelynDbContextBase`) providing manifest-driven schema creation, migration execution, read-only SQL helpers, UTC audit timestamps, and string-backed enum persistence.

For the full table and relationship catalog, see [docs/DATAMODEL.md](../../docs/DATAMODEL.md).

### Project Structure

```text
Summerdawn.Evelyn.Database/
├── Raw/
│   ├── Records/  # raw record types
│   └── Sql/      # manifest-driven raw schema SQL
├── Derived/     # EF Core derived entities, DbContext, and source SQL files
└── App/        # EF Core application-state entities, DbContext, and source SQL files
```

### Key Technologies

- **.NET 10** — target framework
- **Microsoft.EntityFrameworkCore** — EF Core runtime for the derived and application models
- **Microsoft.EntityFrameworkCore.Sqlite** — EF Core SQLite provider
- **Microsoft.Data.Sqlite** — raw SQLite access and low-level connection handling

## Repositories

### Raw Storage

Raw import storage and conversion-time lookup fit a lightweight record/repository boundary better than an EF Core entity graph. The repositories have different transaction requirements:

- `IEvelynRawRepositoryForImport` / `SqliteEvelynRawRepositoryForImport` owns import runs and transactional page writes. It commits the raw payloads and their `Run` checkpoint together so Microsoft can continue after the last committed page. LinkedIn uses only completed scans for its baseline.
- `IEvelynRawRepository` / `SqliteEvelynRawRepository` provides targeted lookups for conversion and enrichment, plus per-source loaders: `LoadContactsAsync`, `LoadLinkedInConnectionsAsync`, `LoadEmailMessagesAsync`, `LoadLinkedInMessagesAsync`, and `LoadCalendarEventsAsync`.
- `IEvelynRawRepositoryForCleanup` / `SqliteEvelynRawRepositoryForCleanup` streams candidate metadata and provides guarded deletes, run history writes and file maintenance.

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
- `Run` (conversion and refinement history)

Conversion and refinement save each `RunEntity` in a separate EF Core context so recording an outcome cannot retry a failed graph save.

Participations are stored canonically against `ContactIdentity`, not directly against `Contact`. Query-facing reads that need a resolved `ContactId` can use the `ParticipationForQuery` view, which joins through `ContactIdentity` and excludes unresolved identities. Query-facing interaction reads that should hide confidential or irrelevant rows can use the `InteractionForQuery` view.

The current global identity-type preference order is `MicrosoftContactId`, `LinkedInProfileUrl`, `EmailAddress`, `InteractionParticipant`, then `InteractionMention`. Interaction participants are separate identities so historical participant names remain stable even when imported source-contact identities later change.

### Application Model

`EvelynAppDbContext` exposes the application database in `app.db` through EF Core.

It owns:

- `Credential`
- `FederationGrant`
- `FederationPeer`

Application data is kept out of `derived.db` so credentials and grants are never queryable by agents.

### Shared Helpers

`EvelynDbContextBase` provides manifest-driven schema creation, migration execution, and read-only SQL helpers for the EF Core databases.

It also centralizes EF-managed audit timestamps so entities implementing the audit interfaces receive UTC `CreatedUtc` and `LastUpdatedUtc` values during `SaveChanges`.

Those audit properties, and every other `DateTime` property in the EF models, are modeled as `DateTime` in C# and persisted as invariant UTC round-trip text (`yyyy-MM-ddTHH:mm:ss.fffffffZ`) by `UtcDateTimeToStringConverter`, which `EvelynDbContextBase` registers for all `DateTime` properties. This matches the format the raw database writes, so timestamps compare and sort correctly as text across the databases. Unspecified values are treated as UTC, local values are converted to UTC, and nulls stay null.

It also configures all enum properties in the EF model to persist as string values, so SQLite stores readable values such as `Date`, `Permanent`, and `ImportedNote` rather than numeric ordinals.

Application-owned IDs in the derived and application databases are stored in SQLite `TEXT` columns and serialized as canonical dashed GUID strings.

Derived provenance-bearing tables standardize on `SourceMethod`, `SourceKind`, `SourceConfidence`, and `SourceEvidence`. Source-backed contacts, identities, and interactions also use `SourceReference` as the stable source lookup key and optional `SourceVersion` as the deterministic-conversion freshness marker.

`ManifestSqlRunner` contains the shared embedded-resource execution logic.

`SqliteManifestRepository` provides the same manifest-driven behavior for the raw SQLite repository.

## Usage

Host projects reference this library for EF Core contexts, SQLite repositories, embedded schema manifests, and database record or entity types.

## Development

Database-specific behavior is covered by the dedicated [Summerdawn.Evelyn.Database.Tests](../../tests/Summerdawn.Evelyn.Database.Tests) project.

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

### Application Tables

1. Add a `.sql` file under `App\Sql\`.
2. Add or update the matching entity type under `App\Entities\`.
3. Expose the set on `EvelynAppDbContext`.
4. Update `App\schema.json`.
5. Update `App\migrations.json` only when you are explicitly asked to add a production migration.
