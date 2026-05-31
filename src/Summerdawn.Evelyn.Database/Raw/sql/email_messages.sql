CREATE TABLE IF NOT EXISTS email_messages (
    message_id            TEXT NOT NULL PRIMARY KEY,
    conversation_id       TEXT,
    internet_message_id   TEXT,
    subject               TEXT,
    body_preview          TEXT,
    body_content_type     TEXT,
    body_content          TEXT,
    from_name             TEXT,
    from_address          TEXT,
    sender_name           TEXT,
    sender_address        TEXT,
    sent_at_utc           TEXT,
    received_at_utc       TEXT,
    created_at_utc        TEXT,
    last_modified_at_utc  TEXT,
    parent_folder_id      TEXT,
    has_attachments       INTEGER NOT NULL DEFAULT 0,
    is_read               INTEGER NOT NULL DEFAULT 0,
    web_link              TEXT,
    source_run_folder     TEXT NOT NULL,
    raw_json              TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_email_messages_conversation_id ON email_messages (conversation_id, sent_at_utc);
CREATE INDEX IF NOT EXISTS idx_email_messages_received_at_utc ON email_messages (received_at_utc);
CREATE INDEX IF NOT EXISTS idx_email_messages_sent_at_utc ON email_messages (sent_at_utc);
CREATE INDEX IF NOT EXISTS idx_email_messages_from_address ON email_messages (from_address);
CREATE INDEX IF NOT EXISTS idx_email_messages_internet_message_id ON email_messages (internet_message_id);
