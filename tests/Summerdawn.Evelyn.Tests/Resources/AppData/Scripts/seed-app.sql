BEGIN;

INSERT INTO FederationGrant (Id, Name, ApiKey, PolicyText, CreatedUtc, LastUpdatedUtc)
VALUES
    ('grant-demo-contacts', 'Demo contact lookup', 'synthetic-grant-key-contacts', 'May ask only whether a named contact exists and see public professional details.', '2026-09-01T09:00:00.0000000Z', '2026-09-01T09:00:00.0000000Z'),
    ('grant-demo-events', 'Demo event recommendations', 'synthetic-grant-key-events', 'May ask for suitable public technology events and introductions, but not private notes.', '2026-09-02T09:00:00.0000000Z', '2026-09-02T09:00:00.0000000Z');

INSERT INTO FederationPeer (Id, Name, ApiKey, EndpointUrl, PolicyText, CreatedUtc, LastUpdatedUtc)
VALUES
    ('peer-northstar-demo', 'Northstar Demo Evelyn', 'synthetic-peer-key-northstar', 'https://northstar-evelyn.example.invalid/api/a2a/federation', 'May ask about public professional roles and technology interests.', '2026-09-03T09:00:00.0000000Z', '2026-09-03T09:00:00.0000000Z'),
    ('peer-lakeview-demo', 'Lakeview Demo Evelyn', 'synthetic-peer-key-lakeview', 'https://lakeview-evelyn.example.invalid/api/a2a/federation', 'May ask about public event-production experience.', '2026-09-04T09:00:00.0000000Z', '2026-09-04T09:00:00.0000000Z');

COMMIT;
