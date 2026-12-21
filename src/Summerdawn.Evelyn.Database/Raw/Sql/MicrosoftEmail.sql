CREATE TABLE IF NOT EXISTS MicrosoftEmail (
    MessageId           TEXT NOT NULL PRIMARY KEY,
    ConversationId      TEXT,
    InternetMessageId   TEXT,
    Subject             TEXT,
    BodyPreview         TEXT,
    FromName            TEXT,
    FromAddress         TEXT,
    SenderName          TEXT,
    SenderAddress       TEXT,
    SentAtUtc           TEXT,
    ReceivedAtUtc       TEXT,
    ChangeKey           TEXT,
    CreatedAtUtc        TEXT,
    LastModifiedAtUtc   TEXT,
    ParticipantsJson    TEXT NOT NULL DEFAULT '[]',
    RunReference        TEXT NOT NULL,
    RawJson             TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_RunReference ON MicrosoftEmail (RunReference);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_ConversationId_SentAtUtc ON MicrosoftEmail (ConversationId, SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_ReceivedAtUtc ON MicrosoftEmail (ReceivedAtUtc);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_SentAtUtc ON MicrosoftEmail (SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_FromAddress ON MicrosoftEmail (FromAddress);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEmail_InternetMessageId ON MicrosoftEmail (InternetMessageId);