CREATE TABLE IF NOT EXISTS EmailMessage (
    MessageId           TEXT NOT NULL PRIMARY KEY,
    ConversationId      TEXT,
    InternetMessageId   TEXT,
    Subject             TEXT,
    BodyPreview         TEXT,
    BodyContentType     TEXT,
    BodyContent         TEXT,
    BodyText            TEXT,
    FromName            TEXT,
    FromAddress         TEXT,
    SenderName          TEXT,
    SenderAddress       TEXT,
    SentAtUtc           TEXT,
    ReceivedAtUtc       TEXT,
    ChangeKey           TEXT,
    CreatedAtUtc        TEXT,
    LastModifiedAtUtc   TEXT,
    ParentFolderId      TEXT,
    HasAttachments      INTEGER NOT NULL DEFAULT 0,
    IsRead              INTEGER NOT NULL DEFAULT 0,
    WebLink             TEXT,
    ParticipantsJson    TEXT NOT NULL DEFAULT '[]',
    SourceRunFolder     TEXT NOT NULL,
    RawJson             TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_EmailMessage_ConversationId_SentAtUtc ON EmailMessage (ConversationId, SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_EmailMessage_ReceivedAtUtc ON EmailMessage (ReceivedAtUtc);
CREATE INDEX IF NOT EXISTS IX_EmailMessage_SentAtUtc ON EmailMessage (SentAtUtc);
CREATE INDEX IF NOT EXISTS IX_EmailMessage_FromAddress ON EmailMessage (FromAddress);
CREATE INDEX IF NOT EXISTS IX_EmailMessage_InternetMessageId ON EmailMessage (InternetMessageId);
