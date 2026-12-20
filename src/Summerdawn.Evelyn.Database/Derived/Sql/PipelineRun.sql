CREATE TABLE IF NOT EXISTS PipelineRun (
    Id                    TEXT NOT NULL PRIMARY KEY,
    Operation             TEXT NOT NULL CHECK (Operation IN ('Convert', 'Refine')),
    Type                  TEXT NOT NULL,
    State                 TEXT NOT NULL,
    DetailsJson           TEXT NOT NULL,
    LastErrorResponseJson TEXT,
    CreatedAtUtc          TEXT NOT NULL,
    UpdatedAtUtc          TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_PipelineRun_Operation_Type_CreatedAtUtc
    ON PipelineRun(Operation, Type, CreatedAtUtc);

CREATE TRIGGER IF NOT EXISTS TR_PipelineRun_Retention
AFTER INSERT ON PipelineRun
BEGIN
    -- A later failed attempt must never displace the last conversion that covered this resource.
    DELETE FROM PipelineRun
    WHERE rowid IN (
        SELECT rowid FROM PipelineRun
        WHERE Operation = NEW.Operation AND Type = NEW.Type
        ORDER BY CreatedAtUtc DESC, rowid DESC
        LIMIT -1 OFFSET 100
    )
    AND julianday(UpdatedAtUtc) < julianday('now', '-30 days')
    AND State <> 'Running'
    AND rowid NOT IN (
        SELECT rowid FROM PipelineRun
        WHERE Operation = 'Convert' AND Type = NEW.Type AND State = 'Completed'
        ORDER BY CreatedAtUtc DESC, rowid DESC
        LIMIT 1
    );
END;
