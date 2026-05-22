CREATE TABLE IF NOT EXISTS linkedin_messages (
    id                          INTEGER PRIMARY KEY AUTOINCREMENT,
    conversation_id             TEXT NOT NULL,
    sent_at_utc                 TEXT NOT NULL,
    subject                     TEXT,
    conversation_title          TEXT,
    folder                      TEXT,
    from_name                   TEXT,
    to_name                     TEXT,
    sender_profile_url          TEXT,
    recipient_profile_urls_json TEXT,
    attachments_json            TEXT,
    content                     TEXT,
    source_run_folder           TEXT NOT NULL,
    raw_json                    TEXT NOT NULL,
    UNIQUE (conversation_id, sent_at_utc, sender_profile_url, from_name)
);
CREATE INDEX IF NOT EXISTS idx_linkedin_messages_conversation_id ON linkedin_messages (conversation_id, sent_at_utc);
CREATE INDEX IF NOT EXISTS idx_linkedin_messages_sent_at_utc ON linkedin_messages (sent_at_utc);
CREATE INDEX IF NOT EXISTS idx_linkedin_messages_sender_profile_url ON linkedin_messages (sender_profile_url);
