CREATE TABLE IF NOT EXISTS import_runs (
    run_id           TEXT NOT NULL PRIMARY KEY,
    source_system    TEXT NOT NULL,
    resource_type    TEXT NOT NULL,
    run_folder       TEXT NOT NULL,
    started_at_utc   TEXT,
    completed_at_utc TEXT,
    imported_at_utc  TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    status           TEXT NOT NULL,
    source_run_json  TEXT
);
