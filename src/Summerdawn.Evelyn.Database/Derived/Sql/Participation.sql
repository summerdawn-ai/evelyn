CREATE TABLE IF NOT EXISTS Participation (
    Id               TEXT NOT NULL PRIMARY KEY,
    InteractionId    TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
    ContactId        TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    SourceMethod     TEXT NOT NULL,
    SourceKind       TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence   TEXT,
    CreatedUtc       TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Participation_Interaction_Contact_SourceMethod
    ON Participation(InteractionId, ContactId, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_Participation_InteractionId
    ON Participation(InteractionId);

CREATE INDEX IF NOT EXISTS IX_Participation_ContactId
    ON Participation(ContactId);
