CREATE TABLE IF NOT EXISTS PipelineRun (
    Id                    TEXT NOT NULL PRIMARY KEY,
    Operation             TEXT NOT NULL CHECK (Operation IN ('Import', 'Cleanup')),
    Type                  TEXT NOT NULL,
    State                 TEXT NOT NULL,
    DetailsJson           TEXT NOT NULL,
    LastErrorResponseJson TEXT,
    CreatedAtUtc          TEXT NOT NULL,
    UpdatedAtUtc          TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_PipelineRun_Operation_Type_CreatedAtUtc ON PipelineRun (Operation, Type, CreatedAtUtc);
CREATE INDEX IF NOT EXISTS IX_PipelineRun_Operation_Type_State_UpdatedAtUtc ON PipelineRun (Operation, Type, State, UpdatedAtUtc);

CREATE TRIGGER IF NOT EXISTS TR_PipelineRun_Retention
AFTER INSERT ON PipelineRun
BEGIN
    -- Rank the entire history before exempting recent activity, resumable imports and live references.
    DELETE FROM PipelineRun
    WHERE rowid IN (
        SELECT rowid FROM PipelineRun
        WHERE Operation = NEW.Operation AND Type = NEW.Type
        ORDER BY CreatedAtUtc DESC, rowid DESC
        LIMIT -1 OFFSET 100
    )
    AND julianday(UpdatedAtUtc) < julianday('now', '-30 days')
    AND State <> 'Running'
    AND NOT (Operation = 'Import' AND State = 'Faulted')
    -- The incremental baseline is the most recently completed import, not necessarily the most recently started one.
    AND rowid NOT IN (
        SELECT rowid FROM PipelineRun
        WHERE Operation = 'Import' AND Type = NEW.Type AND State = 'Completed'
        ORDER BY UpdatedAtUtc DESC, rowid DESC
        LIMIT 1
    )
    AND NOT EXISTS (SELECT 1 FROM MicrosoftEmail WHERE RunReference = 'RunId=' || PipelineRun.Id)
    AND NOT EXISTS (SELECT 1 FROM MicrosoftEvent WHERE RunReference = 'RunId=' || PipelineRun.Id)
    AND NOT EXISTS (SELECT 1 FROM MicrosoftContact WHERE RunReference = 'RunId=' || PipelineRun.Id)
    AND NOT EXISTS (SELECT 1 FROM LinkedInMessage WHERE RunReference = 'RunId=' || PipelineRun.Id)
    AND NOT EXISTS (SELECT 1 FROM LinkedInConnection WHERE RunReference = 'RunId=' || PipelineRun.Id);
END;
