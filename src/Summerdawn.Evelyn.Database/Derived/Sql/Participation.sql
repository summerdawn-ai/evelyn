CREATE TABLE IF NOT EXISTS Participation (
    Id            TEXT NOT NULL PRIMARY KEY,
    InteractionId TEXT NOT NULL REFERENCES Interaction(Id) ON DELETE CASCADE,
    ContactId     TEXT NOT NULL REFERENCES Contact(Id) ON DELETE CASCADE,
    LinkKind      TEXT NOT NULL,
    SourceMethod  TEXT NOT NULL,
    Confidence    REAL,
    Evidence      TEXT,
    CreatedUtc    TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Participation_Interaction_Contact_LinkKind_SourceMethod
    ON Participation(InteractionId, ContactId, LinkKind, SourceMethod);

CREATE INDEX IF NOT EXISTS IX_Participation_InteractionId
    ON Participation(InteractionId);

CREATE INDEX IF NOT EXISTS IX_Participation_ContactId
    ON Participation(ContactId);
