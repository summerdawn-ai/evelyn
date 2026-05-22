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
