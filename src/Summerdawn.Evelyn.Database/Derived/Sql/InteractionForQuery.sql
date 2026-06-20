CREATE VIEW IF NOT EXISTS InteractionForQuery AS
SELECT
    Id,
    Type,
    Title,
    Description,
    Summary,
    StartedAtUtc,
    EndedAtUtc,
    State,
    NeedsEnrichment,
    SourceMethod,
    SourceKind,
    SourceConfidence,
    SourceEvidence,
    SourceReference,
    CreatedUtc,
    LastUpdatedUtc
FROM Interaction
WHERE IsConfidential = 0
  AND IsIrrelevant = 0;
