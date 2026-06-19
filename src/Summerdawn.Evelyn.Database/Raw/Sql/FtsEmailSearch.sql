CREATE VIRTUAL TABLE IF NOT EXISTS FtsEmailSearch USING fts5 (
    MessageId UNINDEXED,
    Subject,
    BodyPreview,
    BodyText,
    content = 'EmailMessage',
    content_rowid = 'rowid'
);
