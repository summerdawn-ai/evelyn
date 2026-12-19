INSERT INTO Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)
VALUES
    ('6c3eed84-aab1-5478-94f4-bf2f3ecee5fa','C. Morgan','C.','Morgan','Juniper Works','Research Lead',NULL,NULL,'Professional','Weak',1,NULL,'Deterministic','MicrosoftContact',1.0,'Fictional synthetic contact.',NULL,'name-uncertainty-v1','2026-01-01T00:00:00.0000000Z','2026-10-14T00:00:00.0000000Z');

INSERT INTO ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, SourceVersion, CreatedUtc, LastUpdatedUtc)
VALUES
    ('546ba445-6a4f-5096-ba49-c979c3a694cc','6c3eed84-aab1-5478-94f4-bf2f3ecee5fa','Morgan, C.','MicrosoftContactId','ms-initial-ambiguity-001','2026-01-01T00:00:00.0000000Z','Deterministic','MicrosoftContact',1.0,'Fictional synthetic contact source.',NULL,'name-uncertainty-v1','2026-01-01T00:00:00.0000000Z','2026-10-14T00:00:00.0000000Z');
