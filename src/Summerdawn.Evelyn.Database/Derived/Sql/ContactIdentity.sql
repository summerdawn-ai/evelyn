CREATE TABLE IF NOT EXISTS ContactIdentity (
    Id           TEXT NOT NULL PRIMARY KEY,
    ContactId    TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    Kind         TEXT NOT NULL,
    Value        TEXT NOT NULL,
    SourceKind   TEXT NOT NULL,
    IsPrimary    INTEGER NOT NULL DEFAULT 0,
    Confidence   REAL,
    Evidence     TEXT,
    CreatedAtUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_Kind_Value
    ON ContactIdentity(Kind, Value);

CREATE INDEX IF NOT EXISTS IX_ContactIdentity_ContactId
    ON ContactIdentity(ContactId);
