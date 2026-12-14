# Readarr v1 work, edition, and cover contract

This document describes the additive, backwards-compatible v1 API fields for
consumers (such as Berea) that need to distinguish a logical work from the
editions/files actually present in a library. Existing fields keep their
current meanings. Consumers must tolerate missing fields and missing values.

## Book files

`GET /api/v1/bookfile?authorId={id}`, `?bookId={id}`, `?bookFileIds={id}` and
`?unmapped=true` all use the same `BookFileResource` shape.

New optional properties:

| Property | Type | Meaning |
| --- | --- | --- |
| `editionId` | positive integer | Local `BookFile.EditionId`; omitted when the file has no local edition. Never a foreign/provider ID. |
| `foreignEditionId` | string | Foreign/provider edition ID of the local edition actually linked by `editionId`; omitted if unavailable. |
| `editionTitle` | string | Title of that same linked edition; omitted if unavailable. It is not the work title and is not a parser guess. |
| `trackNumber` | positive integer | Existing persisted `BookFile.Part`, when positive. Omitted otherwise. |
| `discNumber` | positive integer | Reserved for a persisted disc/disc-number fact when one is available. This version does not persist a file-level disc number, so it is currently omitted. |

Important semantics:

- `bookId` continues to describe the work (`Book`) linked through the file's
  edition. `authorId` continues to describe that work's author.
- A book with multiple editions can return files linked to different
  `editionId` values, including an unmonitored multipart edition and the
  monitored single-file edition.
- `trackNumber` comes only from the already persisted `BookFile.Part` column.
  The API does not read file bodies, invoke tag parsers, or infer order from
  database IDs. There is currently no persisted file-level disc number; clients
  should treat it as unavailable rather than substituting parser
  `audioTags.discNumber`.
- `audioTags` remains a separate, on-demand parser representation and is not the
  source of these additive ordering fields.
- Existing `BookFile.EditionId` is not itself exposed as `bookId`; `bookId` is
  still `Edition.BookId`. Unmapped files retain `bookId: 0` and omit the
  edition fields.

Example (`GET /api/v1/bookfile?authorId=7`):

```json
[
  {
    "id": 501,
    "authorId": 7,
    "bookId": 42,
    "editionId": 100,
    "foreignEditionId": "OL100M",
    "editionTitle": "Unabridged multipart recording",
    "trackNumber": 1,
    "path": "/library/Author/The Work/01.mp3",
    "size": 123456,
    "dateAdded": "2026-01-02T03:04:05Z",
    "quality": { "quality": { "id": 10, "name": "MP3" }, "revision": { "version": 1, "real": 0 } },
    "qualityWeight": 1010,
    "qualityCutoffNotMet": false,
    "indexerFlags": 0,
    "mediaInfo": null
  },
  {
    "id": 502,
    "authorId": 7,
    "bookId": 42,
    "editionId": 101,
    "foreignEditionId": "OL101M",
    "editionTitle": "Single-file recording",
    "path": "/library/Author/The Work/single.m4b",
    "size": 654321,
    "dateAdded": "2026-01-02T03:04:05Z",
    "quality": { "quality": { "id": 12, "name": "M4B" }, "revision": { "version": 1, "real": 0 } },
    "qualityWeight": 1210,
    "qualityCutoffNotMet": false,
    "indexerFlags": 0,
    "mediaInfo": null
  },
  {
    "id": 503,
    "authorId": 0,
    "bookId": 0,
    "path": "/library/Unmapped/unknown.mp3",
    "size": 100,
    "dateAdded": "2026-01-02T03:04:05Z",
    "quality": { "quality": { "id": 10, "name": "MP3" }, "revision": { "version": 1, "real": 0 } },
    "qualityWeight": 1010,
    "qualityCutoffNotMet": false,
    "indexerFlags": 0,
    "mediaInfo": null
  }
]
```

## Books and cover art

`BookResource.title` remains the existing display title, which can come from
the monitored edition. `BookResource.workTitle` is the canonical `Book.Title`
for the logical work and does not change when another edition is selected.

`GET /api/v1/book?authorId={id}` already maps the selected edition's cover to
the local media-cover route; `book.images` is expected to contain a local
`coverType: "cover"` entry when that edition has a cached cover. It has the
shape:

```json
{
  "coverType": "cover",
  "url": "/MediaCover/Books/42/cover.jpg?lastWrite=638...",
  "extension": ".jpg",
  "remoteUrl": "https://covers.openlibrary.org/b/id/...-L.jpg"
}
```

Consumers should use the URL's path/query as the local cached-art reference. A
typical API client can strip the query string and request:

```text
GET /api/v1/mediacover/book/42/cover.jpg
X-Api-Key: <api key>
```

This existing endpoint serves the cached bytes and supports the usual
`X-Api-Key` header authentication; clients should not fetch the remote URL
directly, expose a local filesystem path, or add a general image proxy. The
cover belongs to the edition that supplied it; an absent cover means no local
art is being claimed (and this API does not borrow a cover from a different
edition).

Example (`GET /api/v1/book?authorId=7`):

```json
[
  {
    "id": 42,
    "title": "Single-file recording",
    "workTitle": "The Work",
    "authorId": 7,
    "foreignBookId": "OL42W",
    "foreignEditionId": "OL101M",
    "images": [
      {
        "coverType": "cover",
        "url": "/MediaCover/Books/42/cover.jpg?lastWrite=638000000000000000",
        "extension": ".jpg",
        "remoteUrl": "https://covers.openlibrary.org/b/id/12345-L.jpg"
      }
    ]
  }
]
```

If an edition has no image, `images` is `[]` (not a fabricated cover from
another edition). `workTitle` remains present even when `title` differs.

## Compatibility notes

- All new fields are additive and nullable. JSON serialization omits null
  values, so existing clients see the old fields unchanged.
- `workTitle` is also ignored by `BookResource` update mapping; it is a
  read-only reporting field, not a way to change `Book.Title`.
- List mapping uses the edition rows already joined by the book-file
  repository queries. It does not lazy-load one edition per file.
