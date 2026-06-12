CREATE TABLE IF NOT EXISTS ContactNote (
    Id             TEXT NOT NULL PRIMARY KEY,
    ContactId      TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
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

CREATE INDEX IF NOT EXISTS IX_ContactNote_ContactId
    ON ContactNote(ContactId);
