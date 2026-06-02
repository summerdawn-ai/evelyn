CREATE TABLE IF NOT EXISTS Interaction (
    Id                  TEXT NOT NULL PRIMARY KEY,
    ProcessingState     TEXT NOT NULL,
    Type                TEXT NOT NULL,
    Title               TEXT,
    Description         TEXT,
    Summary             TEXT,
    IsConfidential      INTEGER NOT NULL DEFAULT 0,
    IsIrrelevant        INTEGER NOT NULL DEFAULT 0,
    StartedAtUtc        TEXT,
    EndedAtUtc          TEXT,
    LocationText        TEXT,
    SourceSystem        TEXT NOT NULL,
    SourceEntityType    TEXT NOT NULL,
    SourceEntityId      TEXT NOT NULL,
    SourceReferenceJson TEXT,
    CreatedAtUtc        TEXT NOT NULL,
    UpdatedAtUtc        TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Interaction_Source
    ON Interaction(SourceSystem, SourceEntityType, SourceEntityId);

CREATE INDEX IF NOT EXISTS IX_Interaction_ProcessingState
    ON Interaction(ProcessingState);

CREATE INDEX IF NOT EXISTS IX_Interaction_Type
    ON Interaction(Type);

CREATE INDEX IF NOT EXISTS IX_Interaction_StartedAtUtc
    ON Interaction(StartedAtUtc);
