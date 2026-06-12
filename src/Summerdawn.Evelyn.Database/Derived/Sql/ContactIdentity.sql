CREATE TABLE IF NOT EXISTS ContactIdentity (
    Id               TEXT NOT NULL PRIMARY KEY,
    ContactId        TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    Type             TEXT NOT NULL,
    Value            TEXT NOT NULL,
    IsPrimary        INTEGER NOT NULL DEFAULT 0,
    SourceMethod     TEXT NOT NULL,
    SourceKind       TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence   TEXT,
    CreatedUtc       TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_Type_Value
    ON ContactIdentity(Type, Value);

CREATE INDEX IF NOT EXISTS IX_ContactIdentity_ContactId
    ON ContactIdentity(ContactId);
