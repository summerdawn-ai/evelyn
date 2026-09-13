BEGIN;

INSERT INTO LinkedInProfile (Id, LinkedInProfileUrl, SourceKind, ProfileJson, RawResponseJson, CreatedUtc, LastUpdatedUtc)
VALUES
    ('profile-carla', 'https://www.linkedin.com/in/carla-demo-synthetic', 'Apify', '{"firstName":"Carla","lastName":"Demo","headline":"Research Engineer at Open Systems Lab","location":"Basel"}', '{"synthetic":true}', '2026-06-01T09:00:00Z', '2026-06-01T09:00:00Z'),
    ('profile-daniel', 'https://www.linkedin.com/in/daniel-fiction-synthetic', 'Apify', '{"firstName":"Daniel","lastName":"Fiction","headline":"Event Producer at Lakeview Events","location":"London"}', '{"synthetic":true}', '2026-05-01T09:00:00Z', '2026-05-01T09:00:00Z');

COMMIT;
