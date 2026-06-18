CREATE TABLE IF NOT EXISTS Participation (
    Id                 TEXT NOT NULL PRIMARY KEY,
    InteractionId      TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
    ContactIdentityId  TEXT NOT NULL REFERENCES ContactIdentity(Id) ON DELETE CASCADE,
    SourceMethod       TEXT NOT NULL,
    SourceKind         TEXT NOT NULL,
    SourceConfidence   REAL,
    SourceEvidence     TEXT,
    CreatedUtc         TEXT NOT NULL,
    LastUpdatedUtc     TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Participation_Interaction_ContactIdentity_SourceMethod
    ON Participation(InteractionId, ContactIdentityId, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_Participation_InteractionId
    ON Participation(InteractionId);

CREATE INDEX IF NOT EXISTS IX_Participation_ContactIdentityId
    ON Participation(ContactIdentityId);
