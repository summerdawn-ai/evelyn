BEGIN;

-- These runs describe the existing graph, not the September imports still awaiting conversion.
INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
VALUES
    ('00000000-0000-4000-8000-000000000101', 'Convert', 'MicrosoftEvent', 'Completed', '{"source":1,"created":1,"updated":0,"skipped":0}', '2024-03-11T14:59:59.0000000Z', '2024-03-11T15:00:00.0000000Z'),
    ('00000000-0000-4000-8000-000000000102', 'Refine', 'InteractionEnrichment', 'Completed', '{"processed":1,"skipped":0,"filteredPrivate":0,"filteredIrrelevant":0,"errors":0}', '2024-03-11T15:00:00.0000000Z', '2024-03-11T15:00:03.0000000Z'),
    ('00000000-0000-4000-8000-000000000103', 'Convert', 'MicrosoftEmail', 'Completed', '{"source":1,"created":1,"updated":0,"skipped":0}', '2025-01-10T11:04:59.0000000Z', '2025-01-10T11:05:00.0000000Z'),
    ('00000000-0000-4000-8000-000000000104', 'Refine', 'InteractionEnrichment', 'Completed', '{"processed":1,"skipped":0,"filteredPrivate":0,"filteredIrrelevant":0,"errors":0}', '2025-01-10T11:05:00.0000000Z', '2025-01-10T11:05:02.0000000Z'),
    ('00000000-0000-4000-8000-000000000105', 'Convert', 'MicrosoftEvent', 'Completed', '{"source":2,"created":1,"updated":0,"skipped":1}', '2026-05-12T18:04:59.0000000Z', '2026-05-12T18:05:00.0000000Z'),
    ('00000000-0000-4000-8000-000000000106', 'Refine', 'InteractionEnrichment', 'Completed', '{"processed":1,"skipped":0,"filteredPrivate":0,"filteredIrrelevant":0,"errors":0}', '2026-05-12T18:05:00.0000000Z', '2026-05-12T18:05:04.0000000Z'),
    ('00000000-0000-4000-8000-000000000107', 'Convert', 'MicrosoftEvent', 'Completed', '{"source":3,"created":1,"updated":0,"skipped":2}', '2026-06-05T15:04:59.0000000Z', '2026-06-05T15:05:00.0000000Z'),
    ('00000000-0000-4000-8000-000000000108', 'Refine', 'InteractionEnrichment', 'Completed', '{"processed":1,"skipped":0,"filteredPrivate":0,"filteredIrrelevant":0,"errors":0}', '2026-06-05T15:05:00.0000000Z', '2026-06-05T15:05:03.0000000Z'),
    ('00000000-0000-4000-8000-000000000109', 'Refine', 'ContactRollup', 'Completed', '{"processed":1,"skipped":0,"filteredPrivate":0,"filteredIrrelevant":0,"errors":0}', '2026-08-15T11:59:57.0000000Z', '2026-08-15T12:00:00.0000000Z');

INSERT INTO Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, NeedsEnrichment, LastRollupUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('contact-alice', 'Alice Example', 'Alice', 'Example', 'Northstar Robotics', 'Product Director', 'Product leader interested in responsible AI and robotics.', 'Met at the Alpine Technology Forum in 2024 and stayed in touch through product-community events.', 'Professional', 'Strong', 0, '2026-08-15T12:00:00.0000000Z', 'Llm', 'MicrosoftContact', 0.95, 'Synthetic MCP spike data', '2024-03-11T09:00:00.0000000Z', '2026-08-15T12:00:00.0000000Z'),
    ('contact-ben', 'Ben Sample', 'Ben', 'Sample', 'Helvetic Talent', 'Technology Recruiter', 'Recruiter focused on senior software and AI roles in Switzerland.', 'Introduced by Alice and discussed engineering leadership opportunities twice.', 'Recruiter', 'Medium', 0, '2026-07-20T08:30:00.0000000Z', 'Llm', 'MicrosoftContact', 0.92, 'Synthetic MCP spike data', '2025-01-10T10:00:00.0000000Z', '2026-07-20T08:30:00.0000000Z'),
    ('contact-carla', 'Carla Demo', 'Carla', 'Demo', 'Open Systems Lab', 'Research Engineer', 'Research engineer working on privacy-preserving distributed systems.', 'Worked together on a community workshop about local-first software.', 'Professional', 'Medium', 0, '2026-06-05T15:00:00.0000000Z', 'Llm', 'LinkedInConnection', 0.9, 'Synthetic MCP spike data', '2024-09-18T14:00:00.0000000Z', '2026-06-05T15:00:00.0000000Z'),
    ('contact-daniel', 'Daniel Fiction', 'Daniel', 'Fiction', 'Lakeview Events', 'Event Producer', 'Event producer and hobby musician based in London.', 'Met through a mutual friend while organizing a technology meetup.', 'Friend', 'Weak', 0, '2026-05-12T18:00:00.0000000Z', 'Llm', 'LinkedInConnection', 0.88, 'Synthetic MCP spike data', '2025-05-12T18:00:00.0000000Z', '2026-05-12T18:00:00.0000000Z');

INSERT INTO ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('identity-alice-email', 'contact-alice', 'Alice Example', 'EmailAddress', 'alice@example.test', '2024-03-11T09:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1.0, 'Synthetic MCP spike data', '2024-03-11T09:00:00.0000000Z', '2026-08-15T12:00:00.0000000Z'),
    ('identity-ben-email', 'contact-ben', 'Ben Sample', 'EmailAddress', 'ben@example.test', '2025-01-10T10:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1.0, 'Synthetic MCP spike data', '2025-01-10T10:00:00.0000000Z', '2026-07-20T08:30:00.0000000Z'),
    ('identity-carla-linkedin', 'contact-carla', 'Carla Demo', 'LinkedInProfileUrl', 'https://www.linkedin.com/in/carla-demo-synthetic', '2024-09-18T14:00:00.0000000Z', 'Deterministic', 'LinkedInConnection', 1.0, 'Synthetic MCP spike data', '2024-09-18T14:00:00.0000000Z', '2026-06-05T15:00:00.0000000Z'),
    ('identity-daniel-linkedin', 'contact-daniel', 'Daniel Fiction', 'LinkedInProfileUrl', 'https://www.linkedin.com/in/daniel-fiction-synthetic', '2025-05-12T18:00:00.0000000Z', 'Deterministic', 'LinkedInConnection', 1.0, 'Synthetic MCP spike data', '2025-05-12T18:00:00.0000000Z', '2026-05-12T18:00:00.0000000Z');

INSERT INTO ContactAttribute (Id, ContactId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('attribute-alice-ai', 'contact-alice', 'Topic', 'Responsible AI', 'interested-in', 'Durable', 'Llm', 'EmailConversation', 0.94, 'Synthetic MCP spike data', '2026-02-18T11:00:00.0000000Z', '2026-08-15T12:00:00.0000000Z'),
    ('attribute-alice-zurich', 'contact-alice', 'Location', 'Zurich', 'based-in', 'Durable', 'Llm', 'MicrosoftContact', 0.93, 'Synthetic MCP spike data', '2025-04-02T09:00:00.0000000Z', '2026-08-15T12:00:00.0000000Z'),
    ('attribute-ben-recruiter', 'contact-ben', 'Occupation', 'Recruiter', 'works-as', 'Durable', 'Llm', 'MicrosoftContact', 0.98, 'Synthetic MCP spike data', '2025-01-10T10:00:00.0000000Z', '2026-07-20T08:30:00.0000000Z'),
    ('attribute-ben-zug', 'contact-ben', 'Location', 'Zug', 'based-in', 'Durable', 'Llm', 'EmailConversation', 0.84, 'Synthetic MCP spike data', '2026-03-04T10:00:00.0000000Z', '2026-07-20T08:30:00.0000000Z'),
    ('attribute-carla-privacy', 'contact-carla', 'Topic', 'Privacy-preserving systems', 'specializes-in', 'Durable', 'Llm', 'LinkedInConnection', 0.96, 'Synthetic MCP spike data', '2025-09-03T10:00:00.0000000Z', '2026-06-05T15:00:00.0000000Z'),
    ('attribute-carla-basel', 'contact-carla', 'Location', 'Basel', 'based-in', 'Durable', 'Llm', 'LinkedInConnection', 0.89, 'Synthetic MCP spike data', '2025-09-03T10:00:00.0000000Z', '2026-06-05T15:00:00.0000000Z'),
    ('attribute-daniel-london', 'contact-daniel', 'Location', 'London', 'based-in', 'Durable', 'Llm', 'LinkedInConnection', 0.91, 'Synthetic MCP spike data', '2025-05-12T18:00:00.0000000Z', '2026-05-12T18:00:00.0000000Z'),
    ('attribute-daniel-music', 'contact-daniel', 'Topic', 'Music', 'interested-in', 'Durable', 'Llm', 'LinkedInConnection', 0.86, 'Synthetic MCP spike data', '2025-05-12T18:00:00.0000000Z', '2026-05-12T18:00:00.0000000Z');

INSERT INTO ContactNote (Id, ContactId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('note-alice', 'contact-alice', 'UserNote', 'Alice offered to review an early relationship-intelligence product demo.', 'Llm', 'EmailConversation', 0.9, 'Synthetic MCP spike data', '2026-08-15T12:00:00.0000000Z', '2026-08-15T12:00:00.0000000Z'),
    ('note-ben', 'contact-ben', 'UserNote', 'Ben prefers concise quarterly updates rather than frequent check-ins.', 'Llm', 'EmailConversation', 0.88, 'Synthetic MCP spike data', '2026-07-20T08:30:00.0000000Z', '2026-07-20T08:30:00.0000000Z');

INSERT INTO Interaction (Id, Type, Title, Description, Summary, IsConfidential, IsIrrelevant, StartedAtUtc, EndedAtUtc, NeedsEnrichment, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-alice-forum', 'CalendarEvent', 'Alpine Technology Forum coffee', 'Coffee after the responsible AI panel.', 'Discussed trustworthy AI products and agreed to exchange prototypes.', 0, 0, '2024-03-11T14:00:00.0000000Z', '2024-03-11T14:45:00.0000000Z', 0, 'Llm', 'CalendarEvent', 0.95, 'Synthetic MCP spike data', 'synthetic-event-alice-forum', '2024-03-11T15:00:00.0000000Z', '2024-03-11T15:00:00.0000000Z'),
    ('interaction-ben-intro', 'EmailConversation', 'Introduction to Ben', 'Email introduction from Alice.', 'Alice introduced Ben as a recruiter for senior technology roles.', 0, 0, '2025-01-10T10:00:00.0000000Z', '2025-01-10T11:00:00.0000000Z', 0, 'Llm', 'EmailConversation', 0.95, 'Synthetic MCP spike data', 'synthetic-email-ben-intro', '2025-01-10T11:05:00.0000000Z', '2025-01-10T11:05:00.0000000Z'),
    ('interaction-carla-workshop', 'CalendarEvent', 'Local-first systems workshop', 'Community workshop in Basel.', 'Co-led a practical session about local-first data and privacy.', 0, 0, '2026-06-05T13:00:00.0000000Z', '2026-06-05T15:00:00.0000000Z', 0, 'Llm', 'CalendarEvent', 0.97, 'Synthetic MCP spike data', 'synthetic-event-carla-workshop', '2026-06-05T15:05:00.0000000Z', '2026-06-05T15:05:00.0000000Z'),
    ('interaction-daniel-meetup', 'CalendarEvent', 'London technology meetup planning', 'Video call about event logistics.', 'Discussed speakers, music, and possible venues for a London meetup.', 0, 0, '2026-05-12T17:00:00.0000000Z', '2026-05-12T18:00:00.0000000Z', 0, 'Llm', 'CalendarEvent', 0.91, 'Synthetic MCP spike data', 'synthetic-event-daniel-meetup', '2026-05-12T18:05:00.0000000Z', '2026-05-12T18:05:00.0000000Z');

INSERT INTO Participation (Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('participation-alice-forum', 'interaction-alice-forum', 'identity-alice-email', 'Deterministic', 'CalendarEvent', 1.0, 'Synthetic MCP spike data', '2024-03-11T15:00:00.0000000Z', '2024-03-11T15:00:00.0000000Z'),
    ('participation-ben-intro', 'interaction-ben-intro', 'identity-ben-email', 'Deterministic', 'EmailConversation', 1.0, 'Synthetic MCP spike data', '2025-01-10T11:05:00.0000000Z', '2025-01-10T11:05:00.0000000Z'),
    ('participation-carla-workshop', 'interaction-carla-workshop', 'identity-carla-linkedin', 'Deterministic', 'CalendarEvent', 1.0, 'Synthetic MCP spike data', '2026-06-05T15:05:00.0000000Z', '2026-06-05T15:05:00.0000000Z'),
    ('participation-daniel-meetup', 'interaction-daniel-meetup', 'identity-daniel-linkedin', 'Deterministic', 'CalendarEvent', 1.0, 'Synthetic MCP spike data', '2026-05-12T18:05:00.0000000Z', '2026-05-12T18:05:00.0000000Z');

INSERT INTO InteractionAttribute (Id, InteractionId, Type, Value, Relation, Stability, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-attribute-ai', 'interaction-alice-forum', 'Topic', 'Responsible AI', 'about', 'Permanent', 'Llm', 'CalendarEvent', 0.96, 'Synthetic MCP spike data', '2024-03-11T15:00:00.0000000Z', '2024-03-11T15:00:00.0000000Z'),
    ('interaction-attribute-local-first', 'interaction-carla-workshop', 'Topic', 'Local-first software', 'about', 'Permanent', 'Llm', 'CalendarEvent', 0.97, 'Synthetic MCP spike data', '2026-06-05T15:05:00.0000000Z', '2026-06-05T15:05:00.0000000Z'),
    ('interaction-attribute-music', 'interaction-daniel-meetup', 'Topic', 'Music', 'about', 'Permanent', 'Llm', 'CalendarEvent', 0.9, 'Synthetic MCP spike data', '2026-05-12T18:05:00.0000000Z', '2026-05-12T18:05:00.0000000Z');

INSERT INTO InteractionNote (Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('interaction-note-carla', 'interaction-carla-workshop', 'UserNote', 'Carla suggested a follow-up session on privacy-preserving federation.', 'Llm', 'CalendarEvent', 0.91, 'Synthetic MCP spike data', '2026-06-05T15:05:00.0000000Z', '2026-06-05T15:05:00.0000000Z');


COMMIT;
