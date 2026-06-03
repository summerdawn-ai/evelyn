CREATE TABLE IF NOT EXISTS ContactAttribute (
    Id            TEXT NOT NULL PRIMARY KEY,
    ContactId     TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    Type          TEXT NOT NULL,
    Value         TEXT NOT NULL,
    SourceMethod  TEXT,
    Confidence    REAL,
    Evidence      TEXT,
    CreatedAtUtc  TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactAttribute_Contact_Type_Value_SourceMethod
    ON ContactAttribute(ContactId, Type, Value, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_ContactAttribute_ContactId
    ON ContactAttribute(ContactId);

CREATE INDEX IF NOT EXISTS IX_ContactAttribute_Type_Value
    ON ContactAttribute(Type, Value);
