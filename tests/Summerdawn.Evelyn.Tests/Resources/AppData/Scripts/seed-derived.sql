BEGIN;

INSERT INTO Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('contact-alice', 'Alice Example', 'Alice', 'Example', 'Northstar Robotics', 'Product Director', 'Product leader interested in responsible AI and robotics.', 'Met at the Alpine Technology Forum in 2024 and stayed in touch through product-community events.', 'Professional', 'Strong', 0, '2026-08-15T12:00:00Z', 'Agent', 'MicrosoftContact', 0.95, 'Synthetic MCP spike data', '2024-03-11T09:00:00Z', '2026-08-15T12:00:00Z'),
    ('contact-ben', 'Ben Sample', 'Ben', 'Sample', 'Helvetic Talent', 'Technology Recruiter', 'Recruiter focused on senior software and AI roles in Switzerland.', 'Introduced by Alice and discussed engineering leadership opportunities twice.', 'Recruiter', 'Medium', 0, '2026-07-20T08:30:00Z', 'Agent', 'MicrosoftContact', 0.92, 'Synthetic MCP spike data', '2025-01-10T10:00:00Z', '2026-07-20T08:30:00Z'),
    ('contact-carla', 'Carla Demo', 'Carla', 'Demo', 'Open Systems Lab', 'Research Engineer', 'Research engineer working on privacy-preserving distributed systems.', 'Worked together on a community workshop about local-first software.', 'Professional', 'Medium', 0, '2026-06-05T15:00:00Z', 'Agent', 'LinkedInConnection', 0.9, 'Synthetic MCP spike data', '2024-09-18T14:00:00Z', '2026-06-05T15:00:00Z'),
    ('contact-daniel', 'Daniel Fiction', 'Daniel', 'Fiction', 'Lakeview Events', 'Event Producer', 'Event producer and hobby musician based in London.', 'Met through a mutual friend while organizing a technology meetup.', 'Friend', 'Weak', 0, '2026-05-12T18:00:00Z', 'Agent', 'LinkedInConnection', 0.88, 'Synthetic MCP spike data', '2025-05-12T18:00:00Z', '2026-05-12T18:00:00Z');

INSERT INTO ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('identity-alice-email', 'contact-alice', 'Alice Example', 'EmailAddress', 'alice@example.test', '2024-03-11T09:00:00Z', 'Deterministic', 'MicrosoftContact', 1.0, 'Synthetic MCP spike data', '2024-03-11T09:00:00Z', '2026-08-15T12:00:00Z'),
    ('identity-ben-email', 'contact-ben', 'Ben Sample', 'EmailAddress', 'ben@example.test', '2025-01-10T10:00:00Z', 'Deterministic', 'MicrosoftContact', 1.0, 'Synthetic MCP spike data', '2025-01-10T10:00:00Z', '2026-07-20T08:30:00Z'),
    ('identity-carla-linkedin', 'contact-carla', 'Carla Demo', 'LinkedInProfileUrl', 'https://www.linkedin.com/in/carla-demo-synthetic', '2024-09-18T14:00:00Z', 'Deterministic', 'LinkedInConnection', 1.0, 'Synthetic MCP spike data', '2024-09-18T14:00:00Z', '2026-06-05T15:00:00Z'),
    ('identity-daniel-linkedin', 'contact-daniel', 'Daniel Fiction', 'LinkedInProfileUrl', 'https://www.linkedin.com/in/daniel-fiction-synthetic', '2025-05-12T18:00:00Z', 'Deterministic', 'LinkedInConnection', 1.0, 'Synthetic MCP spike data', '2025-05-12T18:00:00Z', '2026-05-12T18:00:00Z');

INSERT INTO ContactAttribute (Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('attribute-alice-ai', 'contact-alice', 'Topic', 'Responsible AI', 'interested-in', 'Current', 'Agent', 'MicrosoftEmail', 0.94, 'Synthetic MCP spike data', '2026-02-18T11:00:00Z', '2026-08-15T12:00:00Z'),
    ('attribute-alice-zurich', 'contact-alice', 'Location', 'Zurich', 'based-in', 'Current', 'Agent', 'MicrosoftContact', 0.93, 'Synthetic MCP spike data', '2025-04-02T09:00:00Z', '2026-08-15T12:00:00Z'),
    ('attribute-ben-recruiter', 'contact-ben', 'Occupation', 'Recruiter', 'works-as', 'Current', 'Agent', 'MicrosoftContact', 0.98, 'Synthetic MCP spike data', '2025-01-10T10:00:00Z', '2026-07-20T08:30:00Z'),
    ('attribute-ben-zug', 'contact-ben', 'Location', 'Zug', 'based-in', 'Current', 'Agent', 'MicrosoftEmail', 0.84, 'Synthetic MCP spike data', '2026-03-04T10:00:00Z', '2026-07-20T08:30:00Z'),
    ('attribute-carla-privacy', 'contact-carla', 'Topic', 'Privacy-preserving systems', 'specializes-in', 'Current', 'Agent', 'LinkedInProfile', 0.96, 'Synthetic MCP spike data', '2025-09-03T10:00:00Z', '2026-06-05T15:00:00Z'),
    ('attribute-carla-basel', 'contact-carla', 'Location', 'Basel', 'based-in', 'Current', 'Agent', 'LinkedInProfile', 0.89, 'Synthetic MCP spike data', '2025-09-03T10:00:00Z', '2026-06-05T15:00:00Z'),
    ('attribute-daniel-london', 'contact-daniel', 'Location', 'London', 'based-in', 'Current', 'Agent', 'LinkedInProfile', 0.91, 'Synthetic MCP spike data', '2025-05-12T18:00:00Z', '2026-05-12T18:00:00Z'),
    ('attribute-daniel-music', 'contact-daniel', 'Topic', 'Music', 'interested-in', 'Current', 'Agent', 'LinkedInProfile', 0.86, 'Synthetic MCP spike data', '2025-05-12T18:00:00Z', '2026-05-12T18:00:00Z');

INSERT INTO ContactNote (Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('note-alice', 'contact-alice', 'General', 'Alice offered to review an early relationship-intelligence product demo.', 'Agent', 'MicrosoftEmail', 0.9, 'Synthetic MCP spike data', '2026-08-15T12:00:00Z', '2026-08-15T12:00:00Z'),
    ('note-ben', 'contact-ben', 'General', 'Ben prefers concise quarterly updates rather than frequent check-ins.', 'Agent', 'MicrosoftEmail', 0.88, 'Synthetic MCP spike data', '2026-07-20T08:30:00Z', '2026-07-20T08:30:00Z');

INSERT INTO Interaction (Id, Type, Title, Description, Summary, IsConfidential, IsIrrelevant, StartedAtUtc, EndedAtUtc, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-alice-forum', 'CalendarEvent', 'Alpine Technology Forum coffee', 'Coffee after the responsible AI panel.', 'Discussed trustworthy AI products and agreed to exchange prototypes.', 0, 0, '2024-03-11T14:00:00Z', '2024-03-11T14:45:00Z', 0, 'Agent', 'MicrosoftEvent', 0.95, 'Synthetic MCP spike data', 'synthetic-event-alice-forum', '2024-03-11T15:00:00Z', '2024-03-11T15:00:00Z'),
    ('interaction-ben-intro', 'EmailConversation', 'Introduction to Ben', 'Email introduction from Alice.', 'Alice introduced Ben as a recruiter for senior technology roles.', 0, 0, '2025-01-10T10:00:00Z', '2025-01-10T11:00:00Z', 0, 'Agent', 'MicrosoftEmail', 0.95, 'Synthetic MCP spike data', 'synthetic-email-ben-intro', '2025-01-10T11:05:00Z', '2025-01-10T11:05:00Z'),
    ('interaction-carla-workshop', 'CalendarEvent', 'Local-first systems workshop', 'Community workshop in Basel.', 'Co-led a practical session about local-first data and privacy.', 0, 0, '2026-06-05T13:00:00Z', '2026-06-05T15:00:00Z', 0, 'Agent', 'MicrosoftEvent', 0.97, 'Synthetic MCP spike data', 'synthetic-event-carla-workshop', '2026-06-05T15:05:00Z', '2026-06-05T15:05:00Z'),
    ('interaction-daniel-meetup', 'CalendarEvent', 'London technology meetup planning', 'Video call about event logistics.', 'Discussed speakers, music, and possible venues for a London meetup.', 0, 0, '2026-05-12T17:00:00Z', '2026-05-12T18:00:00Z', 0, 'Agent', 'MicrosoftEvent', 0.91, 'Synthetic MCP spike data', 'synthetic-event-daniel-meetup', '2026-05-12T18:05:00Z', '2026-05-12T18:05:00Z');

INSERT INTO Participation (Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('participation-alice-forum', 'interaction-alice-forum', 'identity-alice-email', 'Deterministic', 'MicrosoftEvent', 1.0, 'Synthetic MCP spike data', '2024-03-11T15:00:00Z', '2024-03-11T15:00:00Z'),
    ('participation-ben-intro', 'interaction-ben-intro', 'identity-ben-email', 'Deterministic', 'MicrosoftEmail', 1.0, 'Synthetic MCP spike data', '2025-01-10T11:05:00Z', '2025-01-10T11:05:00Z'),
    ('participation-carla-workshop', 'interaction-carla-workshop', 'identity-carla-linkedin', 'Deterministic', 'MicrosoftEvent', 1.0, 'Synthetic MCP spike data', '2026-06-05T15:05:00Z', '2026-06-05T15:05:00Z'),
    ('participation-daniel-meetup', 'interaction-daniel-meetup', 'identity-daniel-linkedin', 'Deterministic', 'MicrosoftEvent', 1.0, 'Synthetic MCP spike data', '2026-05-12T18:05:00Z', '2026-05-12T18:05:00Z');

INSERT INTO InteractionAttribute (Id, InteractionId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-attribute-ai', 'interaction-alice-forum', 'Topic', 'Responsible AI', 'about', 'Historical', 'Agent', 'MicrosoftEvent', 0.96, 'Synthetic MCP spike data', '2024-03-11T15:00:00Z', '2024-03-11T15:00:00Z'),
    ('interaction-attribute-local-first', 'interaction-carla-workshop', 'Topic', 'Local-first software', 'about', 'Historical', 'Agent', 'MicrosoftEvent', 0.97, 'Synthetic MCP spike data', '2026-06-05T15:05:00Z', '2026-06-05T15:05:00Z'),
    ('interaction-attribute-music', 'interaction-daniel-meetup', 'Topic', 'Music', 'about', 'Historical', 'Agent', 'MicrosoftEvent', 0.9, 'Synthetic MCP spike data', '2026-05-12T18:05:00Z', '2026-05-12T18:05:00Z');

INSERT INTO InteractionNote (Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-note-carla', 'interaction-carla-workshop', 'General', 'Carla suggested a follow-up session on privacy-preserving federation.', 'Agent', 'MicrosoftEvent', 0.91, 'Synthetic MCP spike data', '2026-06-05T15:05:00Z', '2026-06-05T15:05:00Z');

UPDATE Contact SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE ContactIdentity SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE ContactAttribute SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE ContactNote SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE Interaction SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE InteractionAttribute SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE InteractionNote SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE Participation SET SourceMethod = 'Llm' WHERE SourceMethod = 'Agent';
UPDATE ContactAttribute SET SourceKind = 'LinkedInConnection' WHERE SourceKind = 'LinkedInProfile';
UPDATE ContactAttribute SET Stability = 'Durable' WHERE Stability = 'Current';
UPDATE ContactAttribute SET Stability = 'Permanent' WHERE Stability = 'Historical';
UPDATE InteractionAttribute SET Stability = 'Durable' WHERE Stability = 'Current';
UPDATE InteractionAttribute SET Stability = 'Permanent' WHERE Stability = 'Historical';
UPDATE Contact SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE Contact SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE ContactIdentity SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE ContactIdentity SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE ContactAttribute SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE ContactAttribute SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE ContactNote SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE ContactNote SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE Interaction SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE Interaction SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE InteractionAttribute SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE InteractionAttribute SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE InteractionNote SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE InteractionNote SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE Participation SET SourceKind = 'EmailConversation' WHERE SourceKind = 'MicrosoftEmail';
UPDATE Participation SET SourceKind = 'CalendarEvent' WHERE SourceKind = 'MicrosoftEvent';
UPDATE ContactNote SET Type = 'UserNote' WHERE Type = 'General';
UPDATE InteractionNote SET Type = 'UserNote' WHERE Type = 'General';

COMMIT;
