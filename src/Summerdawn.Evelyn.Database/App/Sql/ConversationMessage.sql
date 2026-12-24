CREATE TABLE IF NOT EXISTS ConversationMessage (
    Id              TEXT NOT NULL PRIMARY KEY,
    ConversationId  TEXT NOT NULL REFERENCES Conversation(Id) ON DELETE CASCADE,
    ParentMessageId TEXT REFERENCES ConversationMessage(Id),
    Sequence        INTEGER NOT NULL,
    Role            TEXT NOT NULL,
    Text            TEXT NOT NULL,
    MessageJson     TEXT NOT NULL,
    CreatedUtc      TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ConversationMessage_ConversationId_Sequence
    ON ConversationMessage(ConversationId, Sequence);

CREATE INDEX IF NOT EXISTS IX_ConversationMessage_ParentMessageId
    ON ConversationMessage(ParentMessageId);
