CREATE TABLE IF NOT EXISTS ContactIdentity (
    Id               TEXT NOT NULL PRIMARY KEY,
    ContactId        TEXT REFERENCES Contact(Id) ON DELETE CASCADE,
    DisplayName      TEXT,
    Type             TEXT NOT NULL,
    Value            TEXT,
    SourceCreatedUtc TEXT,
    NeedsDeduplication INTEGER NOT NULL DEFAULT 0,
    SourceMethod     TEXT NOT NULL,
    SourceKind       TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence   TEXT,
    CreatedUtc       TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_Type_Value_DisplayName
    ON ContactIdentity(Type, Value, DisplayName);

CREATE INDEX IF NOT EXISTS IX_ContactIdentity_ContactId
    ON ContactIdentity(ContactId);

CREATE INDEX IF NOT EXISTS IX_ContactIdentity_NeedsDeduplication
    ON ContactIdentity(NeedsDeduplication);
