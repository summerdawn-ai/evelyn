CREATE TABLE IF NOT EXISTS ContactIdentity (
    Id               TEXT NOT NULL PRIMARY KEY,
    ContactId        TEXT REFERENCES Contact(Id) ON DELETE CASCADE,
    DisplayName      TEXT,
    Type             TEXT NOT NULL,
    Value            TEXT,
    SourceCreatedUtc TEXT,
    SourceMethod     TEXT NOT NULL,
    SourceKind       TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence   TEXT,
    SourceReference  TEXT,
    SourceVersion    TEXT,
    CreatedUtc       TEXT NOT NULL,
    LastUpdatedUtc   TEXT NOT NULL,
    CHECK (
        Type NOT IN ('MicrosoftContactId', 'LinkedInProfileUrl', 'EmailAddress')
        OR Value IS NOT NULL
    )
);

DROP INDEX IF EXISTS UX_ContactIdentity_Type_Value_DisplayName;

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_DurableValue
    ON ContactIdentity(Type, Value)
    WHERE Type IN ('MicrosoftContactId', 'LinkedInProfileUrl', 'EmailAddress');

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_ParticipantValue_DisplayName
    ON ContactIdentity(Type, Value, DisplayName)
    WHERE Type = 'InteractionParticipant' AND Value IS NOT NULL;

CREATE INDEX IF NOT EXISTS IX_ContactIdentity_ContactId
    ON ContactIdentity(ContactId);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ContactIdentity_SourceKind_SourceReference
    ON ContactIdentity(SourceKind, SourceReference)
    WHERE SourceReference IS NOT NULL;
