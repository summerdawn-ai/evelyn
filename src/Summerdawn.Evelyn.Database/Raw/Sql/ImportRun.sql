CREATE TABLE IF NOT EXISTS ImportRun (
    RunId           TEXT NOT NULL PRIMARY KEY,
    SourceSystem    TEXT NOT NULL,
    ResourceType    TEXT NOT NULL,
    RunFolder       TEXT NOT NULL,
    StartedAtUtc    TEXT,
    CompletedAtUtc  TEXT,
    ImportedAtUtc   TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
    Status          TEXT NOT NULL,
    SourceRunJson   TEXT
);
