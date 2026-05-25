# Design Notes

Running log of non-obvious design decisions so we remember why things are the way they are.

---

## Tools: Microsoft Downloader (`download-microsoft`)

- **No Graph SDK** — using a plain `HttpClient` with a custom `GraphAuthenticationHandler`
  that acquires a Bearer token via `ClientSecretCredential` (OAuth client credentials flow).
  The SDK would bring in a large dependency tree and hide the HTTP details we care about.
- **`$top=200`, not `odata.maxpagesize`** — the `Prefer: odata.maxpagesize` header is
  silently ignored on standard Graph endpoints; it only works on delta endpoints. We use
  `$top` as a query parameter instead.
- **Immutable IDs** — every request includes `Prefer: IdType="ImmutableId"` so item IDs
  stay stable across exports and are safe to use as database keys.
- **Page files, not item files** — each API response page is saved as a single compact JSON
  file (`page-NNNNNN-<timestamp>.json`). Splitting into per-item files is deferred to a
  separate processing step so the downloader stays simple and fast.
- **Resumable runs** — `run.json` records `nextLink` and the last completed page number.
  `--continue-from <runFolder>` reads that state and picks up in a new timestamped
  subfolder, continuing page numbering from where the previous run left off.
- **Resilience** — `Microsoft.Extensions.Http.Resilience` with 20 retries, exponential
  backoff (5 s base, 5 min cap, jitter), honouring `Retry-After` headers. Designed to
  survive sustained 429 bursts (e.g. leave running over lunch).
- **Default `$select`** — a curated set of email fields is selected by default (subject,
  body, sender, recipients, dates, conversation ID, importance, etc.) excluding
  attachments. Pass `--select` to override.

## Tools: Microsoft CalendarView Downloader (`download-microsoft-calendarview`)

- **Use `calendarView` for bounded history windows** — Graph `/users/{id}/calendar/calendarView`
  expands recurring series into occurrences and exceptions within the requested time range,
  which is a better fit for interaction-history backfills than `/events`.
- **Explicit window, not OData filtering** — the tool takes `--start` and `--end` because
  `calendarView` is range-defined. This keeps the request semantics aligned with Graph's
  intended model for recurring-event expansion.
- **Same page-file/run-folder conventions** — output remains one JSON page per file with a
  `run.json` manifest so comparison and later imports can reuse the same operational model.
- **Omit `createdDateTime` and `lastModifiedDateTime` from the default `$select`** —
  Microsoft documents that `calendarView` doesn't support selecting those properties.
- **Use `changeKey` for change detection on overlapping re-imports** — every Graph event has
  a `changeKey` property (an opaque version token, similar to an ETag) that changes whenever
  the event is modified (title, attendees, body, time, etc.). It *is* selectable on
  `calendarView`. Storing it alongside each event allows a future re-import pass to compare
  the stored vs. fetched `changeKey` and skip events that haven't changed, or flag updated
  events for reprocessing.

---

## Tools: LinkedIn Downloader (`download-linkedin`)

- **Bearer token only** — LinkedIn's Member Data Portability API uses a long-lived access
  token; there is no token-refresh flow implemented. Regenerate the token if it expires.
- **Pagination follows `rel=next` links exclusively** — LinkedIn's `paging.count` and
  `paging.total` fields are unreliable (see
  [tools/Summerdawn.Evelyn.Downloader.LinkedIn/README.md](tools/Summerdawn.Evelyn.Downloader.LinkedIn/README.md)
  for a full explanation of the API's unusual behaviour). The only correct termination
  signal is a 404 response.
- **`start` is a page index, not an item offset** — do not multiply by `count`. The API
  stores data as fixed-size (~802 KB) JSON blobs; page item counts vary accordingly.
- **Domains supported**: `CONNECTIONS` (`--connections`) and `INBOX` (`--messages`).
  Other domains exist in the DMA API but are not needed for this project.
- **`UserId` for folder naming only** — the LinkedIn user ID from settings is used solely
  to construct the output path (`<output>/<userId>/Connections|Inbox/...`). It is never
  sent in an API request.

---

## Database: SQLite ingest store

- **SQLite over SQL Server Compact / LocalDB** — SQLite is embedded, file-based, actively
  maintained, cross-platform, and requires no service installation. SQL Server Compact is
  effectively dead, and LocalDB still pulls in SQL Server-specific tooling/runtime
  assumptions that are unnecessary for a local prototype.
- **Database path in LocalAppData** — the ingest database lives at
  `%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.db` so it behaves like per-user application
  state rather than repo data.
- **SQL treated as a first-class language** — each table or FTS object lives in its own
  `.sql` file under `src/Summerdawn.Evelyn.Database\sql`, and `schema.json` defines the
  exact execution order for database creation.
- **Schema-driven initialization** — the database library loads `schema.json` plus embedded
  SQL resources and executes them idempotently. This keeps schema definition in SQL while
  avoiding a separate database-project build step.
- **Hybrid relational + raw JSON model** — hot query fields are promoted into indexed scalar
  columns, while full source payloads are preserved in `raw_json` for traceability and
  future model iterations.
- **Helper tables for repeated participants** — email recipients and calendar attendees are
  normalized into `email_participants` and `calendar_attendees` so filtering by sender,
  recipient, or attendee stays index-friendly. SQLite has JSON functions, but array
  membership queries are a worse fit for the access patterns we already know we need.
- **FTS only where it helps** — FTS5 indexes are used for email and calendar subjects rather
  than full message bodies, keeping search useful without inflating the prototype
  unnecessarily.
- **Importer as reusable CLI, not ad-hoc scripts** — the import path is a .NET command-line
  tool (`Summerdawn.Evelyn.Importer`) so the ingest process is repeatable, testable, and
  ready to evolve into a user-runnable local setup later.
