CREATE TABLE IF NOT EXISTS InteractionAttribute (
    Id             TEXT NOT NULL PRIMARY KEY,
    InteractionId  TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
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

CREATE UNIQUE INDEX IF NOT EXISTS UX_InteractionAttribute_Interaction_Type_Value_Relation_Source
    ON InteractionAttribute(InteractionId, Type, Value, Relation, SourceKind, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_InteractionAttribute_InteractionId
    ON InteractionAttribute(InteractionId);

CREATE INDEX IF NOT EXISTS IX_InteractionAttribute_Type_Value_Relation
    ON InteractionAttribute(Type, Value, Relation);
