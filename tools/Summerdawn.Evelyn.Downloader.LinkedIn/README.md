# LinkedIn DMA Downloader

Downloads LinkedIn member snapshot data (connections, inbox messages) using the
[Member Data Portability API](https://learn.microsoft.com/en-us/linkedin/dma/member-data-portability/).

## Usage

```
download-linkedin --connections --settings appsettings.json --output ./export/linkedin
download-linkedin --messages    --settings appsettings.json --output ./export/linkedin
download-linkedin --messages    --continue-from ./export/linkedin/me@example.com/Inbox/20260101T120000Z
```

## Settings

```json
{
  "LinkedIn": {
    "UserId": "me@example.com",
    "AccessToken": "..."
  }
}
```

`UserId` is only used for naming the output folder — it is not sent in any API request.

## Output layout

```
<output>/<userId>/<Connections|Inbox>/<runTimestamp>/
  run.json
  page-000001-<timestamp>.json
  page-000002-<timestamp>.json
  ...
```

---

## API behaviour (weird, documented here for posterity)

### Endpoint

```
GET https://api.linkedin.com/rest/memberSnapshotData?q=criteria&domain=<DOMAIN>&start=<N>
```

Required headers: `Authorization: Bearer <token>`, `Linkedin-Version: 202312`,
`X-Restli-Protocol-Version: 2.0.0`.

### Pagination

The response contains a `paging` object:

```json
{
  "paging": {
    "start": 0,
    "count": 10,
    "total": 16,
    "links": [{ "rel": "next", "href": "...?start=1&count=10" }]
  }
}
```

**None of the numeric fields mean what you'd expect:**

- `count` — a page-size hint sent back verbatim; **completely unrelated** to the number of
  items actually returned in `snapshotData`.
- `total` — **meaningless**. For a 4-page messages export LinkedIn returned `total=16`;
  for a 1-page connections export it returned `total=3`. Neither number corresponds to
  pages, items, or anything else we could identify.
- `start` — a **page index** (0, 1, 2, …), not an item offset. Do not multiply by `count`.

The **only reliable navigation mechanism** is `paging.links[rel=next].href`. Follow that
URL's `start=N` parameter to get the next page. Stop when you receive a 404.

### Why pages have different item counts but the same byte size

LinkedIn appears to store snapshot data as pre-built JSON files of a fixed byte size
(roughly **~802 KB** per page for messages). When a new item arrives it is appended to the
current file; when the file reaches the size limit a new one is started.

Consequently:

- The **most recent** items end up on page 0 — however many fit since the last size
  rollover. In the observed export this was **42 messages at 31.8 KB** (the partial
  current page).
- Older pages are full-size blobs: pages 1–3 were **801.9 KB, 802.7 KB, and 802.1 KB**
  containing **1298, 1065, and 1016 items** respectively — different item counts, same
  file size.
- You **cannot infer whether you are on the last page** from the item count, because every
  full page will have a different count depending on how large each individual item is.

The correct termination condition is: keep following `rel=next` links until you receive a
**404**, then you are done.
