CREATE VIRTUAL TABLE IF NOT EXISTS fts_calendar_search USING fts5 (
    event_id UNINDEXED,
    subject,
    body_preview,
    content = 'calendar_events',
    content_rowid = 'rowid'
);
