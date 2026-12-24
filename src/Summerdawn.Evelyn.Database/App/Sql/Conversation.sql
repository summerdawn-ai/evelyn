CREATE TABLE IF NOT EXISTS Conversation (
    Id             TEXT NOT NULL PRIMARY KEY,
    AgentKey       TEXT NOT NULL,
    IsolationKey   TEXT NOT NULL,
    SessionKey     TEXT NOT NULL,
    MessageCount   INTEGER NOT NULL,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Conversation_AgentKey_IsolationKey_SessionKey
    ON Conversation(AgentKey, IsolationKey, SessionKey);
