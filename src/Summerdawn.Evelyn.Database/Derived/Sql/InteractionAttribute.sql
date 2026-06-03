CREATE TABLE IF NOT EXISTS InteractionAttribute (
    Id            TEXT NOT NULL PRIMARY KEY,
    InteractionId TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
    Type          TEXT NOT NULL,
    Value         TEXT NOT NULL,
    SourceMethod  TEXT,
    Confidence    REAL,
    Evidence      TEXT,
    CreatedUtc    TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_InteractionAttribute_Interaction_Type_Value_SourceMethod
    ON InteractionAttribute(InteractionId, Type, Value, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_InteractionAttribute_InteractionId
    ON InteractionAttribute(InteractionId);

CREATE INDEX IF NOT EXISTS IX_InteractionAttribute_Type_Value
    ON InteractionAttribute(Type, Value);
