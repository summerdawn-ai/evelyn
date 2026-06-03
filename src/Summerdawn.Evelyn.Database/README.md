# Summerdawn.Evelyn.Database

Owns all SQLite database definitions and repository implementations for Evelyn. SQL files are compiled as embedded resources; no runtime file paths to SQL are required.

## Databases

Evelyn currently uses three SQLite database files:

| File | Purpose |
|---|---|
| `raw.db` | Raw ingest data: emails, calendar events, contacts, LinkedIn connections and messages |
| `clean.db` | Enriched query graph: contacts, interactions, identities, attributes, LinkedIn profiles |
| `derived.db` | Refactor target database for derived contacts, interactions, participations, and workflow state |

The files are stored in `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\` by default. Cross-database
queries can be performed at runtime by attaching one database to the other with
`ATTACH DATABASE` — for example, an enrichment pipeline reading from `raw.db` and writing to
`clean.db` or `derived.db`.

The clean repository currently owns the batch enrichment bridge between those databases: it reads
raw snapshots, performs cross-database loads with `ATTACH DATABASE`, and writes deterministic or
LLM-enriched results back into `clean.db`. The new derived repository is being introduced side by
side as the target shape for the refactored pipeline.

## Structure

```
Summerdawn.Evelyn.Database
├── SqliteManifestRepository.cs   # Abstract base class for raw, clean, and derived repositories
├── Raw
│   ├── IEvelynRawRepository.cs
│   ├── SqliteEvelynRawRepository.cs
│   ├── schema.json               # Ordered list of SQL files run by CreateAsync
│   ├── migrations.json           # Ordered list of migration SQL files
│   └── Sql                       # Table definitions, indexes, and FTS
├── Derived
│   ├── Records                   # Record types for the derived database
│   ├── IEvelynDerivedRepository.cs
│   ├── SqliteEvelynDerivedRepository.cs
│   ├── schema.json
│   ├── migrations.json
│   └── Sql
└── Clean
    ├── IEvelynCleanRepository.cs
    ├── SqliteEvelynCleanRepository.cs
    ├── schema.json
    ├── migrations.json
    └── Sql
```

## SqliteManifestRepository

Abstract base class inherited by `SqliteEvelynRawRepository`, `SqliteEvelynCleanRepository`, and
`SqliteEvelynDerivedRepository`. Provides shared schema, migration, connection, and protected
query-execution helpers:

- **`CreateAsync`** — runs all SQL files listed in `schema.json` using `IF NOT EXISTS` guards, making it safe to call against an existing database.
- **`MigrateAsync`** — applies migration files listed in `migrations.json` that have not yet been run. Applied migrations are tracked in a `_migrations` table created automatically on first use.
- **`OpenConnection`** — opens a SQLite connection with `PRAGMA foreign_keys = ON`.
- **`ExecuteReadOnlyQueryAsync`** — shared protected helper for read-only `SELECT` / `WITH` queries.

SQL files are resolved as embedded resources, namespaced by the subclass's assembly namespace (e.g. `Summerdawn.Evelyn.Database.Raw.sql.contacts.sql`).

## Raw tables

| Table | Description |
|---|---|
| `import_runs` | Tracks import run metadata |
| `email_messages` | Raw email messages |
| `email_participants` | Participants for each email |
| `calendar_events` | Raw calendar events |
| `calendar_attendees` | Attendees for each calendar event |
| `contacts` | Raw contacts (including personal notes) |
| `linkedin_connections` | LinkedIn connections |
| `linkedin_messages` | LinkedIn inbox messages |
| `email_search` | FTS5 virtual table over email messages |
| `calendar_search` | FTS5 virtual table over calendar events |

## Clean tables

| Table | Description |
|---|---|
| `contacts` | Enriched contact records |
| `contact_identities` | Email addresses, phone numbers, and other identifiers per contact |
| `contact_attributes` | Key-value attributes attached to contacts |
| `interactions` | Emails, meetings, messages, and other interaction events |
| `interaction_contacts` | Links interactions to participants |
| `interaction_attributes` | Key-value attributes attached to interactions |
| `source_processing` | Tracks which raw source items have been processed into clean data |
| `public_linkedin_profiles` | Legacy clean-database cache for public LinkedIn profiles |

## Derived tables

| Table | Description |
|---|---|
| `Contact` | Derived contact entities for the refactored pipeline |
| `ContactIdentity` | Identity values such as email addresses and profile URLs per contact |
| `LinkedInProfile` | Cached public LinkedIn profile payloads used during derived contact enrichment |
| `Interaction` | Derived interaction entities with workflow state |
| `Participation` | First-class interaction-contact links with provenance |
| `InteractionAttribute` | Attributes attached to interactions, such as topic tags |
| `ContactAttribute` | Attributes attached to contacts, such as topic tags |

## Enrichment repository surface

`IEvelynCleanRepository` is intentionally broader than ad-hoc query execution. In addition to
`ExecuteQueryAsync`, it exposes enrichment-focused batch methods such as:

- `LoadRawEnrichmentSnapshotAsync`
- `ReplaceDeterministicBuildAsync`
- `LoadInteractionEnrichmentCandidatesAsync`
- `LoadInteractionEnrichmentSourceAsync`
- `SaveInteractionEnrichmentAsync`
This keeps raw/clean SQL in the repository layer and lets the service layer orchestrate
high-level enrichment phases without embedding SQL strings in the core services.

`IEvelynDerivedRepository` now owns the LinkedIn-profile cache used by the refactored stage-three
pipeline, including:

- `LoadPendingLinkedInProfileUrlsAsync`
- `UpsertLinkedInProfileAsync`
- `LoadLinkedInProfileAsync`

## Adding tables

1. Add a `.sql` file to `Raw/sql/`, `Clean/sql/`, or `Derived/Sql/` using `CREATE TABLE IF NOT EXISTS`.
2. Add the filename to the corresponding `schema.json` at the appropriate position.
3. Run `dotnet build` to confirm the resource embeds without errors.

## Adding migrations

1. Add a numbered `.sql` file to `Raw/sql/migrations/`, `Clean/sql/migrations/`, or `Derived/Sql/Migrations/` (e.g. `003_add_foo.sql`).
2. Append the filename to the corresponding `migrations.json`.

Migrations are applied once per database file and skipped on subsequent runs. They are tracked by filename in the `_migrations` table.

## Dependencies

- **Microsoft.Data.Sqlite** — SQLite access
- **Microsoft.Extensions.Logging.Abstractions** — `ILogger` abstractions for repository constructors
