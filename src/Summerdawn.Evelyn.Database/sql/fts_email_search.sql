CREATE VIRTUAL TABLE IF NOT EXISTS fts_email_search USING fts5 (
    message_id UNINDEXED,
    subject,
    body_preview,
    content = 'email_messages',
    content_rowid = 'rowid'
);
