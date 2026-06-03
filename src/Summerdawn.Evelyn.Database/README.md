# Summerdawn.Evelyn.Database

Owns Evelyn's SQLite schemas and repository implementations. SQL files are embedded resources; schema creation and migrations do not rely on runtime file paths.

## Databases

Evelyn currently uses three SQLite databases:

| File | Purpose |
|---|---|
| `raw.db` | Imported Outlook and LinkedIn source material |
| `derived.db` | Contacts, interactions, participations, attributes, and workflow state |
| `shared.db` | Shared cache data, currently public LinkedIn profile payloads |

`clean.db` is obsolete legacy state and is not part of the active repository surface.

## Structure

```text
Summerdawn.Evelyn.Database/
├── SqliteManifestRepository.cs
├── Raw/
│   ├── sql/
│   ├── EnrichmentRecords.cs
│   ├── IEvelynRawRepository.cs
│   ├── schema.json
│   ├── migrations.json
│   ├── SqliteEvelynRawRepository.cs
│   └── SqliteEvelynRawRepository.Enrichment.cs
├── Derived/
│   ├── Records/
│   ├── Sql/
│   ├── ContactRecordWithIdentities.cs
│   ├── EnrichInteractionContext.cs
│   ├── IEvelynDerivedRepository.cs
│   ├── InteractionRecordWithParticipations.cs
│   ├── schema.json
│   ├── migrations.json
│   └── SqliteEvelynDerivedRepository.cs
└── Shared/
    ├── Records/
    ├── Sql/
    ├── IEvelynSharedRepository.cs
    ├── schema.json
    ├── migrations.json
    └── SqliteEvelynSharedRepository.cs
```

## Repository responsibilities

### `SqliteManifestRepository`

Shared base class for the concrete repositories. It provides:

- `CreateAsync` — executes the SQL files listed in `schema.json`
- `MigrateAsync` — applies the migration files listed in `migrations.json`
- `OpenConnection` — opens a SQLite connection with foreign keys enabled
- shared protected query helpers for repository implementations

The repository methods are idempotent where appropriate, but the dev harness create commands intentionally add their own "fail if the file already exists" guard before calling `CreateAsync`.

### Raw repository

`IEvelynRawRepository` owns:

- raw import storage
- raw lookup methods
- `LoadRawEnrichmentSnapshotAsync`

The raw snapshot loader now reads `raw.db` directly. It does not rely on a clean database bridge or `ATTACH DATABASE`.

### Derived repository

`IEvelynDerivedRepository` owns:

- stage-two convert writes
- stage-three enrichment reads and writes
- query-agent SQL execution against the derived graph

### Shared repository

`IEvelynSharedRepository` owns persistent shared-cache storage. Today that surface is the `LinkedInProfile` cache used by contact enrichment.

## Tables

### Raw tables

| Table | Description |
|---|---|
| `import_runs` | Import run metadata |
| `email_messages` | Raw email messages |
| `email_participants` | Recipients and other participants for email messages |
| `calendar_events` | Raw calendar events |
| `calendar_attendees` | Attendees for calendar events |
| `contacts` | Raw Outlook contacts, including personal notes |
| `linkedin_connections` | Raw LinkedIn connections |
| `linkedin_messages` | Raw LinkedIn inbox messages |
| `email_search` | FTS5 index over email content |
| `calendar_search` | FTS5 index over calendar content |

### Derived tables

| Table | Description |
|---|---|
| `Contact` | Derived contacts |
| `ContactIdentity` | Contact identities such as email addresses and LinkedIn profile URLs |
| `ContactAttribute` | Structured contact attributes |
| `Interaction` | Derived interactions with workflow state |
| `Participation` | First-class interaction-contact links with provenance |
| `InteractionAttribute` | Structured interaction attributes such as topic tags |

### Shared tables

| Table | Description |
|---|---|
| `LinkedInProfile` | Cached public LinkedIn profile payloads used by contact enrichment |

## Adding schema files

1. Add a `.sql` file under `Raw\sql\`, `Derived\Sql\`, or `Shared\Sql\`.
2. Add the filename to the corresponding `schema.json` in execution order.
3. Build the project to confirm the resource embeds correctly.

## Adding migrations

1. Add a migration file under the relevant SQL folder.
2. Append the filename to the corresponding `migrations.json`.

Applied migrations are tracked per database file in the `_migrations` table.

## Dependencies

- **Microsoft.Data.Sqlite** — SQLite access
- **Microsoft.Extensions.Logging.Abstractions** — repository logging abstractions where needed
