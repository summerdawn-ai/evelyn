CREATE TABLE IF NOT EXISTS Interaction (
    Id               TEXT NOT NULL PRIMARY KEY,
    ProcessingState  TEXT NOT NULL,
    Type             TEXT NOT NULL,
    Title            TEXT,
    Description      TEXT,
    Summary          TEXT,
    IsConfidential   INTEGER NOT NULL DEFAULT 0,
    IsIrrelevant     INTEGER NOT NULL DEFAULT 0,
    StartedAtUtc     TEXT,
    EndedAtUtc       TEXT,
    SourceMethod     TEXT NOT NULL,
    SourceKind       TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence   TEXT,
    SourceReference  TEXT NOT NULL,
    CreatedUtc       TEXT NOT NULL,
    LastUpdatedUtc   TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Interaction_SourceKind_SourceReference
    ON Interaction(SourceKind, SourceReference);

CREATE INDEX IF NOT EXISTS IX_Interaction_ProcessingState
    ON Interaction(ProcessingState);

CREATE INDEX IF NOT EXISTS IX_Interaction_Type
    ON Interaction(Type);

CREATE INDEX IF NOT EXISTS IX_Interaction_StartedAtUtc
    ON Interaction(StartedAtUtc);
