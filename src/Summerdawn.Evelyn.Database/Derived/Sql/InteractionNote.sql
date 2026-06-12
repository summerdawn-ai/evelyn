CREATE TABLE IF NOT EXISTS InteractionNote (
    Id             TEXT NOT NULL PRIMARY KEY,
    InteractionId  TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
    Type           TEXT NOT NULL,
    Text           TEXT NOT NULL,
    ObservedUtc    TEXT,
    SourceMethod   TEXT NOT NULL,
    SourceKind     TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence TEXT,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_InteractionNote_InteractionId
    ON InteractionNote(InteractionId);
