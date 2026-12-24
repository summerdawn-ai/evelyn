-- Exposes participations joined through ContactIdentity to a resolved ContactId.
-- Rows where ContactIdentity.ContactId IS NULL are excluded — those identities are
-- still pending deduplication and should not surface in query or rollup results.
CREATE VIEW IF NOT EXISTS ParticipationForQuery AS
SELECT
    p.Id,
    p.InteractionId,
    ci.ContactId,
    p.ContactIdentityId,
    p.SourceMethod,
    p.SourceKind,
    p.SourceConfidence,
    p.SourceEvidence,
    p.CreatedUtc,
    p.LastUpdatedUtc
FROM Participation p
JOIN ContactIdentity ci ON ci.Id = p.ContactIdentityId
WHERE ci.ContactId IS NOT NULL;
