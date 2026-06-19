CREATE VIRTUAL TABLE IF NOT EXISTS FtsCalendarSearch USING fts5 (
    EventId UNINDEXED,
    Subject,
    BodyPreview,
    BodyText,
    content = 'CalendarEvent',
    content_rowid = 'rowid'
);
