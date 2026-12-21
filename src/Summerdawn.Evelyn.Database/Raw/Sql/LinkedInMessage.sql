CREATE TABLE IF NOT EXISTS LinkedInMessage (
    Id                       INTEGER PRIMARY KEY AUTOINCREMENT,
    ConversationId           TEXT NOT NULL,
    SentAtUtc                TEXT NOT NULL,
    Subject                  TEXT,
    ConversationTitle        TEXT,
    Folder                   TEXT,
    FromName                 TEXT,
    ToName                   TEXT,
    SenderProfileUrl         TEXT,
    RecipientProfileUrlsJson TEXT,
    AttachmentsJson          TEXT,
    Content                  TEXT,
    RunReference             TEXT NOT NULL,
    RawJson                  TEXT NOT NULL,
    UNIQUE (ConversationId, SentAtUtc, SenderProfileUrl, FromName)
);
CREATE INDEX IF NOT EXISTS IX_LinkedInMessage_RunReference ON LinkedInMessage (RunReference);
CREATE INDEX IF NOT EXISTS IX_LinkedInMessage_ConversationId_SentAtUtc ON LinkedInMessage (ConversationId, SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_LinkedInMessage_SentAtUtc ON LinkedInMessage (SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_LinkedInMessage_SenderProfileUrl ON LinkedInMessage (SenderProfileUrl);
