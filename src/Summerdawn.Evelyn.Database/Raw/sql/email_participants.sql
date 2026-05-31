CREATE TABLE IF NOT EXISTS email_participants (
    id           INTEGER PRIMARY KEY AUTOINCREMENT,
    message_id   TEXT NOT NULL REFERENCES email_messages (message_id) ON DELETE CASCADE,
    role         TEXT NOT NULL,
    display_name TEXT,
    address      TEXT,
    ordinal      INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS idx_email_participants_message_id ON email_participants (message_id);
CREATE INDEX IF NOT EXISTS idx_email_participants_role_address ON email_participants (role, address);
CREATE INDEX IF NOT EXISTS idx_email_participants_address ON email_participants (address);
