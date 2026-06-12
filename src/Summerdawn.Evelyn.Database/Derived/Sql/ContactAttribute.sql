CREATE TABLE IF NOT EXISTS ContactAttribute (
    Id             TEXT NOT NULL PRIMARY KEY,
    ContactId      TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    Type           TEXT NOT NULL,
    Value          TEXT NOT NULL,
    Relation       TEXT,
    ObservedUtc    TEXT,
    Stability      TEXT NOT NULL,
    SourceMethod   TEXT NOT NULL,
    SourceKind     TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence TEXT,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactAttribute_Contact_Type_Value_Relation_Source
    ON ContactAttribute(ContactId, Type, Value, Relation, SourceKind, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_ContactAttribute_ContactId
    ON ContactAttribute(ContactId);

CREATE INDEX IF NOT EXISTS IX_ContactAttribute_Type_Value_Relation
    ON ContactAttribute(Type, Value, Relation);
