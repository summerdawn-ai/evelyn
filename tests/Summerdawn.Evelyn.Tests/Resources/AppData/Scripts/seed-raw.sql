BEGIN;

INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
VALUES
    ('00000000-0000-4000-8000-000000000001', 'Import', 'MicrosoftContact', 'Completed', '{"userId":"synthetic","maxSourceTimestampUtc":"2026-09-14T08:01:00Z","select":"id","lastCompletedPageNumber":1,"importedItemCount":1,"pageSize":200}', '2026-09-14T08:20:00.0000000Z', '2026-09-14T08:20:01.0000000Z'),
    ('00000000-0000-4000-8000-000000000002', 'Import', 'MicrosoftEmail', 'Completed', '{"userId":"synthetic","maxSourceTimestampUtc":"2026-09-14T08:05:00Z","select":"id","lastCompletedPageNumber":1,"importedItemCount":1,"pageSize":200}', '2026-09-14T08:20:01.0000000Z', '2026-09-14T08:20:02.0000000Z'),
    ('00000000-0000-4000-8000-000000000003', 'Import', 'MicrosoftEvent', 'Completed', '{"userId":"synthetic","select":"id","lastCompletedPageNumber":1,"importedItemCount":1,"pageSize":200}', '2026-09-14T08:20:02.0000000Z', '2026-09-14T08:20:03.0000000Z'),
    ('00000000-0000-4000-8000-000000000004', 'Import', 'LinkedInConnection', 'Completed', '{"userId":"synthetic","maxSourceTimestampUtc":"2026-09-14T00:00:00Z","lastCompletedPageNumber":1,"importedItemCount":1}', '2026-09-14T08:20:03.0000000Z', '2026-09-14T08:20:04.0000000Z'),
    ('00000000-0000-4000-8000-000000000005', 'Import', 'LinkedInMessage', 'Completed', '{"userId":"synthetic","maxSourceTimestampUtc":"2026-09-14T08:15:00Z","lastCompletedPageNumber":1,"importedItemCount":1}', '2026-09-14T08:20:04.0000000Z', '2026-09-14T08:20:05.0000000Z');

INSERT INTO MicrosoftContact (
    ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes,
    MobilePhone, BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson,
    ChangeKey, CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson)
VALUES (
    'dummy-contact-evelyn', 'Evelyn Example', 'Evelyn', 'Example', 'Northstar Robotics',
    'Platform Engineer', 'Synthetic raw contact for the Server CLI pipeline proof of concept.',
    '+41 44 555 0101', '[]', '[]',
    '[{"Name":"Work","Address":"evelyn@example.test"}]', '["Synthetic"]',
    'dummy-change-1', '2026-09-14T08:01:00Z', '2026-09-14T08:01:00Z',
    'RunId=00000000-0000-4000-8000-000000000001', '{"id":"dummy-contact-evelyn","displayName":"Evelyn Example"}');

INSERT INTO MicrosoftEmail (
    MessageId, ConversationId, InternetMessageId, Subject, BodyPreview, FromName, FromAddress,
    SenderName, SenderAddress, SentAtUtc, ReceivedAtUtc, ChangeKey, CreatedAtUtc,
    LastModifiedAtUtc, ParticipantsJson, RunReference, RawJson)
VALUES (
    'dummy-message-1', 'dummy-conversation-1', '<dummy-message-1@example.test>',
    'Synthetic pipeline check-in',
    'A synthetic message used to verify raw conversion and refinement.',
    'Evelyn Example', 'evelyn@example.test', 'Evelyn Example', 'evelyn@example.test',
    '2026-09-14T08:05:00Z', '2026-09-14T08:05:00Z', 'dummy-change-2',
    '2026-09-14T08:05:00Z', '2026-09-14T08:05:00Z',
    '[{"Name":"Evelyn Example","Address":"evelyn@example.test"}]',
    'RunId=00000000-0000-4000-8000-000000000002',
    '{"id":"dummy-message-1","conversationId":"dummy-conversation-1","subject":"Synthetic pipeline check-in"}');

INSERT INTO MicrosoftEvent (
    EventId, IcalUid, SeriesMasterId, Type, Subject, BodyPreview, BodyContentType, BodyContent,
    BodyText, OrganizerName, OrganizerAddress, StartAtUtc, EndAtUtc, StartTimezone, EndTimezone,
    IsAllDay, IsCancelled, IsOrganizer, ShowAs, LocationDisplayName, CategoriesJson, ChangeKey,
    CreatedAtUtc, LastModifiedAtUtc, AttendeesJson, RunReference, RawJson)
VALUES (
    'dummy-event-1', 'dummy-event-1@example.test', NULL, 'singleInstance',
    'Synthetic pipeline review', 'A synthetic event for the pipeline proof of concept.',
    'text', 'A synthetic event for the pipeline proof of concept.',
    'A synthetic event for the pipeline proof of concept.',
    'Evelyn Example', 'evelyn@example.test', '2026-09-14T09:00:00Z',
    '2026-09-14T10:00:00Z', 'UTC', 'UTC', 0, 0, 1, 'busy',
    'Synthetic Lab', '["Synthetic"]', 'dummy-change-3', '2026-09-14T08:10:00Z',
    '2026-09-14T08:10:00Z', '[]', 'RunId=00000000-0000-4000-8000-000000000003',
    '{"id":"dummy-event-1","subject":"Synthetic pipeline review"}');

INSERT INTO LinkedInConnection (
    ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn,
    EmailAddress, RunReference, RawJson)
VALUES (
    'https://www.linkedin.com/in/evelyn-example-synthetic', 'Evelyn', 'Example',
    'Evelyn Example', 'Northstar Robotics', 'Platform Engineer', '2026-09-14',
    'evelyn@example.test', 'RunId=00000000-0000-4000-8000-000000000004',
    '{"First Name":"Evelyn","Last Name":"Example","URL":"https://www.linkedin.com/in/evelyn-example-synthetic"}');

INSERT INTO LinkedInMessage (
    ConversationId, SentAtUtc, Subject, ConversationTitle, Folder, FromName, ToName,
    SenderProfileUrl, RecipientProfileUrlsJson, AttachmentsJson, Content, RunReference, RawJson)
VALUES (
    'dummy-linkedin-conversation', '2026-09-14T08:15:00Z', NULL,
    'Synthetic LinkedIn conversation', 'Inbox', 'Evelyn Example', 'Owner',
    'https://www.linkedin.com/in/evelyn-example-synthetic', '[]', '[]',
    'A synthetic LinkedIn message for the pipeline proof of concept.',
    'RunId=00000000-0000-4000-8000-000000000005',
    '{"conversationId":"dummy-linkedin-conversation","content":"A synthetic LinkedIn message."}');

COMMIT;
