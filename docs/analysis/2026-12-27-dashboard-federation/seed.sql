-- From the repository root, use the three fresh demo directories described in ../2026-12-27-dashboard-federation.md.
PRAGMA foreign_keys = ON;
ATTACH 'tmp/dashboard-demo/owner/app.db' AS owner_app;
ATTACH 'tmp/dashboard-demo/owner/graph.db' AS owner_graph;
ATTACH 'tmp/dashboard-demo/nathan/app.db' AS nathan_app;
ATTACH 'tmp/dashboard-demo/nathan/graph.db' AS nathan_graph;
ATTACH 'tmp/dashboard-demo/lea/app.db' AS lea_app;
ATTACH 'tmp/dashboard-demo/lea/graph.db' AS lea_graph;

BEGIN;

-- Owner
INSERT INTO owner_graph.Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('205615a9-40ca-45d5-9b87-0281620ea9ac', 'Maya Keller', 'Maya', 'Keller', 'Studio Keller', 'Illustrator', 'Swiss illustrator and cartographer. Draws cycling maps by hand.', 'Leo introduced us during a group bike ride around Lake Zurich in May 2022. We connected on LinkedIn the next day.', 'Friend', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2022-05-21T11:00:00.0000000Z', '2022-05-21T11:00:00.0000000Z'),
    ('f212afa4-3637-4f6d-90ea-64649b127e70', 'Leo Meier', 'Leo', 'Meier', 'Lake Cycles', 'Bicycle mechanic', 'Organizes group bike rides in Zürich.', 'Introduced me to Maya.', 'Friend', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2021-03-08T11:00:00.0000000Z', '2021-03-08T11:00:00.0000000Z'),
    ('8c622d37-7dd8-4c15-87dc-6b7f8d05a05f', 'Nathan Adler', 'Nathan', 'Adler', 'Walden Ventures', 'Founder', 'Knows startup founders and product marketing specialists.', 'We trade introductions through our Evelyn agents.', 'Friend', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2023-05-20T11:00:00.0000000Z', '2023-05-20T11:00:00.0000000Z'),
    ('b4c33b03-3cb2-4815-b8da-360a85e42c38', 'Lea Maurer', 'Lea', 'Maurer', 'Night School', 'Software engineer', 'Organizes local developer workshops.', 'We occasionally ask one another for introductions.', 'Friend', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-03-15T11:00:00.0000000Z', '2025-03-15T11:00:00.0000000Z');

INSERT INTO owner_graph.ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('270fbd86-d760-4747-a895-41d5d83a85f8', '205615a9-40ca-45d5-9b87-0281620ea9ac', 'Maya Keller', 'EmailAddress', 'maya@example.test', '2022-05-21T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2022-05-21T11:00:00.0000000Z', '2022-05-21T11:00:00.0000000Z'),
    ('c7a4c99f-61bc-4272-8c0a-21b93cd90fb7', '205615a9-40ca-45d5-9b87-0281620ea9ac', 'Maya Keller', 'LinkedInProfileUrl', 'https://example.test/in/maya-keller', '2022-05-22T11:00:00.0000000Z', 'Deterministic', 'LinkedInConnection', 1, 'Fictional demo record', '2022-05-22T11:00:00.0000000Z', '2022-05-22T11:00:00.0000000Z'),
    ('91e1021c-c19b-4055-bf5e-e4c52eb6b9e3', 'f212afa4-3637-4f6d-90ea-64649b127e70', 'Leo Meier', 'EmailAddress', 'leo@example.test', '2021-03-08T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2021-03-08T11:00:00.0000000Z', '2021-03-08T11:00:00.0000000Z'),
    ('7906cead-df4f-4041-99ff-96e76f5f96da', '8c622d37-7dd8-4c15-87dc-6b7f8d05a05f', 'Nathan Adler', 'EmailAddress', 'nathan@example.test', '2023-05-20T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2023-05-20T11:00:00.0000000Z', '2023-05-20T11:00:00.0000000Z'),
    ('ca7f7d9c-f269-409f-bbe3-f42e214e42e8', 'b4c33b03-3cb2-4815-b8da-360a85e42c38', 'Lea Maurer', 'EmailAddress', 'lea@example.test', '2025-03-15T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-03-15T11:00:00.0000000Z', '2025-03-15T11:00:00.0000000Z');

INSERT INTO owner_graph.Interaction (Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)
VALUES
    ('a3eaafc1-c416-4564-b20d-ac3467774140', 'CalendarEvent', 'Saturday bike ride around Lake Zurich', 'Met Maya through Leo on the ride. She is an illustrator working on a hand-drawn map of quiet cycling routes around the lake.', 'Met Maya through Leo on the ride. She is an illustrator working on a hand-drawn map of quiet cycling routes around the lake.', '2022-05-21T11:00:00.0000000Z', '2022-05-21T12:00:00.0000000Z', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', 'd4492599-3b9b-412c-9922-733a27b759ae', '2022-05-21T11:00:00.0000000Z', '2022-05-21T11:00:00.0000000Z'),
    ('5c8025ca-9d44-4efe-9341-bac8f44d2828', 'EmailConversation', 'First sketch of the lakeshore', 'Maya sent a first sketch of the lakeshore for her map of quiet cycling routes.', 'Maya sent a first sketch of the lakeshore for her map of quiet cycling routes.', '2023-06-05T11:00:00.0000000Z', '2023-06-05T12:00:00.0000000Z', 'Deterministic', 'EmailConversation', 1, 'Fictional demo record', '93ca8cd4-2ae3-47b6-a131-89e01940f17c', '2023-06-05T11:00:00.0000000Z', '2023-06-05T11:00:00.0000000Z'),
    ('9f2fd706-bd99-4581-89fa-63a9fa089f6c', 'CalendarEvent', 'Coffee with Maya in Basel', 'Caught up at a café in Basel. Maya had just found a publisher for her cycling map.', 'Caught up at a café in Basel. Maya had just found a publisher for her cycling map.', '2026-09-12T11:00:00.0000000Z', '2026-09-12T12:00:00.0000000Z', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', 'c8890f0b-7869-4fea-8cc9-a8ac99bb7c4c', '2026-09-12T11:00:00.0000000Z', '2026-09-12T11:00:00.0000000Z'),
    ('9a2b3546-3035-41d7-ba9e-2a3ee17b15e1', 'CalendarEvent', 'Lunch with Nathan', 'We talked about Evelyn, my self-hosted relationship assistant. Nathan offered to introduce me to a product marketer from his network when I launch.', 'We talked about Evelyn, my self-hosted relationship assistant. Nathan offered to introduce me to a product marketer from his network when I launch.', '2026-11-12T11:00:00.0000000Z', '2026-11-12T12:00:00.0000000Z', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', 'd6e06698-cafe-48ba-bbec-ff615977d4ac', '2026-11-12T11:00:00.0000000Z', '2026-11-12T11:00:00.0000000Z');

INSERT INTO owner_graph.InteractionNote (Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('073b16b4-0407-4497-a42d-21dc18ee3e1f', 'a3eaafc1-c416-4564-b20d-ac3467774140', 'UserNote', 'Met Maya through Leo on the ride. She is an illustrator working on a hand-drawn map of quiet cycling routes around the lake.', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2022-05-21T11:00:00.0000000Z', '2022-05-21T11:00:00.0000000Z'),
    ('35403925-8e92-4559-8821-3228efbd7331', '9f2fd706-bd99-4581-89fa-63a9fa089f6c', 'UserNote', 'Caught up at a café in Basel. Maya had just found a publisher for her cycling map.', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-09-12T11:00:00.0000000Z', '2026-09-12T11:00:00.0000000Z'),
    ('10ecfb58-2c6e-44a8-a120-ab060ce2424d', '9a2b3546-3035-41d7-ba9e-2a3ee17b15e1', 'UserNote', 'We talked about Evelyn, my self-hosted relationship assistant. Nathan offered to introduce me to a product marketer from his network when I launch.', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-11-12T11:00:00.0000000Z', '2026-11-12T11:00:00.0000000Z');

INSERT INTO owner_graph.Participation (Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('a9605ea2-c57a-4e40-bf1f-949ee619ce0e', 'a3eaafc1-c416-4564-b20d-ac3467774140', '270fbd86-d760-4747-a895-41d5d83a85f8', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2022-05-21T11:00:00.0000000Z', '2022-05-21T11:00:00.0000000Z'),
    ('8260651c-5640-4997-9fc3-42efcaa2947b', '5c8025ca-9d44-4efe-9341-bac8f44d2828', '270fbd86-d760-4747-a895-41d5d83a85f8', 'Deterministic', 'EmailConversation', 1, 'Fictional demo record', '2023-06-05T11:00:00.0000000Z', '2023-06-05T11:00:00.0000000Z'),
    ('0a3d99c6-50d0-49b2-b8c4-af2c030ceeac', '9f2fd706-bd99-4581-89fa-63a9fa089f6c', '270fbd86-d760-4747-a895-41d5d83a85f8', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-09-12T11:00:00.0000000Z', '2026-09-12T11:00:00.0000000Z'),
    ('b678ccef-de77-4de9-af45-452d393fa96f', '9a2b3546-3035-41d7-ba9e-2a3ee17b15e1', '7906cead-df4f-4041-99ff-96e76f5f96da', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-11-12T11:00:00.0000000Z', '2026-11-12T11:00:00.0000000Z');

-- Nathan
INSERT INTO nathan_graph.Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('95f08609-9caa-427e-a126-8f5a46b15bc8', 'Sofia Marin', 'Sofia', 'Marin', 'Small Hours Studio', 'Product marketing lead', 'Product marketer specializing in launching self-hosted software and privacy-focused AI tools. She helps founders with positioning and reaching early adopters.', 'Worked together on two software launches. Happy to make an introduction.', 'Professional', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2023-04-15T11:00:00.0000000Z', '2023-04-15T11:00:00.0000000Z'),
    ('72e9301b-82ee-45fb-89b1-b90f5eff110a', 'Robin Blum', 'Robin', 'Blum', 'Maple Street', 'Industrial designer', 'Furniture and lighting design.', 'Met through a supplier.', 'Professional', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-01-20T11:00:00.0000000Z', '2025-01-20T11:00:00.0000000Z');

INSERT INTO nathan_graph.ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('56d6ebfe-c399-4d73-9388-e184d0b18f75', '95f08609-9caa-427e-a126-8f5a46b15bc8', 'Sofia Marin', 'EmailAddress', 'sofia@example.test', '2023-04-15T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2023-04-15T11:00:00.0000000Z', '2023-04-15T11:00:00.0000000Z'),
    ('9655ee29-dd2f-492b-8f53-abfeb6a4edab', '72e9301b-82ee-45fb-89b1-b90f5eff110a', 'Robin Blum', 'EmailAddress', 'robin@example.test', '2025-01-20T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-01-20T11:00:00.0000000Z', '2025-01-20T11:00:00.0000000Z');

INSERT INTO nathan_graph.Interaction (Id, Type, Title, Description, Summary, StartedAtUtc, EndedAtUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, SourceReference, CreatedUtc, LastUpdatedUtc)
VALUES
    ('94c8150b-b738-4a56-89ea-93abdb1f6fc6', 'CalendarEvent', 'Product launch retrospective', 'Sofia led positioning and recruited the first 200 beta testers for a self-hosted developer tool.', 'Sofia led positioning and recruited the first 200 beta testers for a self-hosted developer tool.', '2026-08-18T11:00:00.0000000Z', '2026-08-18T12:00:00.0000000Z', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '02d4d4f7-5ac4-4d62-94e4-124d9b20759d', '2026-08-18T11:00:00.0000000Z', '2026-08-18T11:00:00.0000000Z');

INSERT INTO nathan_graph.InteractionNote (Id, InteractionId, Type, Text, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('8aa14b4c-a8d8-4c28-a7a0-5fadd0227efc', '94c8150b-b738-4a56-89ea-93abdb1f6fc6', 'UserNote', 'Sofia led positioning and recruited the first 200 beta testers for a self-hosted developer tool.', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-08-18T11:00:00.0000000Z', '2026-08-18T11:00:00.0000000Z');

INSERT INTO nathan_graph.Participation (Id, InteractionId, ContactIdentityId, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('6f2c947a-44c3-488d-bd41-4aba55adb066', '94c8150b-b738-4a56-89ea-93abdb1f6fc6', '56d6ebfe-c399-4d73-9388-e184d0b18f75', 'Deterministic', 'CalendarEvent', 1, 'Fictional demo record', '2026-08-18T11:00:00.0000000Z', '2026-08-18T11:00:00.0000000Z');

-- Lea
INSERT INTO lea_graph.Contact (Id, DisplayName, GivenName, FamilyName, PrimaryCompany, PrimaryTitle, Summary, History, Relationship, RelationshipStrength, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('8d79b81d-1df7-4427-87f9-7cb43034402a', 'Jonas Frei', 'Jonas', 'Frei', 'Alpine Code', 'Community organizer', 'Runs a Zurich developer meetup for people building local-first software and welcomes short technical demos.', 'We organize technical events together.', 'Professional', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2024-02-24T11:00:00.0000000Z', '2024-02-24T11:00:00.0000000Z'),
    ('c2641f49-6be5-4656-9e8b-e78965c02382', 'Eva Meier', 'Eva', 'Meier', 'Sandstone', 'Backend developer', 'Distributed systems engineer.', 'Former teammate.', 'Professional', 'Strong', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-02-05T11:00:00.0000000Z', '2025-02-05T11:00:00.0000000Z');

INSERT INTO lea_graph.ContactIdentity (Id, ContactId, DisplayName, Type, Value, SourceCreatedUtc, SourceMethod, SourceKind, SourceConfidence, SourceEvidence, CreatedUtc, LastUpdatedUtc)
VALUES
    ('fce3aca2-6e89-4f2b-81cd-29a450c52cd6', '8d79b81d-1df7-4427-87f9-7cb43034402a', 'Jonas Frei', 'EmailAddress', 'jonas@example.test', '2024-02-24T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2024-02-24T11:00:00.0000000Z', '2024-02-24T11:00:00.0000000Z'),
    ('14315c22-728b-4068-85f7-685f90a77cb9', 'c2641f49-6be5-4656-9e8b-e78965c02382', 'Eva Meier', 'EmailAddress', 'eva@example.test', '2025-02-05T11:00:00.0000000Z', 'Deterministic', 'MicrosoftContact', 1, 'Fictional demo record', '2025-02-05T11:00:00.0000000Z', '2025-02-05T11:00:00.0000000Z');

-- Generate a fresh grant key on each peer. Only the owner has outbound peers.
INSERT INTO nathan_app.FederationGrant (Id, Name, ApiKey, PolicyText, CreatedUtc, LastUpdatedUtc)
VALUES ('9e364545-d9ab-4aba-b427-ca0148f5a9da', 'Björn', lower(hex(randomblob(32))),
        'For professional introductions in marketing, publicity and software launches, share matching names, professional experience and whether I know them personally. No contact details or private notes.',
        '2026-12-01T11:00:00.0000000Z', '2026-12-01T11:00:00.0000000Z');
INSERT INTO owner_app.FederationPeer (Id, Name, ApiKey, EndpointUrl, PolicyText, CreatedUtc, LastUpdatedUtc)
SELECT '654bf4f1-4c09-4ce1-a5f4-f37a6aa51f04', 'Nathan', ApiKey, 'http://localhost:51832/api/a2a/federation', PolicyText, CreatedUtc, LastUpdatedUtc
FROM nathan_app.FederationGrant WHERE Id = '9e364545-d9ab-4aba-b427-ca0148f5a9da';

INSERT INTO lea_app.FederationGrant (Id, Name, ApiKey, PolicyText, CreatedUtc, LastUpdatedUtc)
VALUES ('1dacddcd-7062-46de-87a9-ef6061ab6ae1', 'Björn', lower(hex(randomblob(32))),
        'For introductions to developers and technical community organizers, share names and professional work only. Never share contact details or private notes.',
        '2026-12-01T11:00:00.0000000Z', '2026-12-01T11:00:00.0000000Z');
INSERT INTO owner_app.FederationPeer (Id, Name, ApiKey, EndpointUrl, PolicyText, CreatedUtc, LastUpdatedUtc)
SELECT '6a1442a6-0be1-45be-bc49-418c010ad3ad', 'Lea', ApiKey, 'http://localhost:51833/api/a2a/federation', PolicyText, CreatedUtc, LastUpdatedUtc
FROM lea_app.FederationGrant WHERE Id = '1dacddcd-7062-46de-87a9-ef6061ab6ae1';

COMMIT;
