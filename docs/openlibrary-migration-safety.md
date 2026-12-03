# Open Library migration and refresh safety

This fork uses Open Library identifiers: authors `OL…A`, works `OL…W`, editions
`OL…M`. Legacy Goodreads identifiers and custom/local content do not become
Open Library records by changing a prefix. Resolve identities using authority
cross-references, ISBNs, and reviewed bibliographies; leave uncertain matches
unresolved. Do not merge local records merely because a search returns one work.

## Refresh is not deletion authority

An absent, filtered, incomplete, or unavailable provider record must not remove
an existing local author, book, edition, series, or series link. This includes
unmonitored records, automatic books without files, and custom content. Explicit
user deletion remains available; refresh no longer infers permission to delete
from an empty response.

In particular, migration of a book's work ID does not migrate its edition IDs.
Existing edition row IDs, monitoring choices, and BookFile associations must
survive even if Open Library cannot enumerate those editions. Missing children
are retained and are not published as removed in refresh events.

Author work listings are discovery summaries. The transient
`Book.IsPartialMetadata` flag makes refresh fetch full work/edition details before
applying a summary to a local book. It is not a database column. Book refresh
retains the current author when that author is among the returned contributors;
a provider author mismatch is logged and leaves the local record unchanged,
rather than silently changing an author's identity or reparenting a book.

## Provider contracts

- Author works and work editions are paginated until the advertised catalogue
  size is reached. Missing, malformed, truncated, repeated, or overlapping pages
  fail the operation rather than returning a partial catalogue as complete.
- `IProvideBookInfo.GetBookInfo` returns the **author ID** in tuple position one,
  the work in position two, and author metadata in position three. A work ID is
  never passed to the author endpoint.
- Unsupported legacy/custom IDs do not cause guessed Open Library requests.
- Older caches can contain duplicate URLs after concurrent cache misses. Reads
  use the most recently refreshed row, with row ID as a deterministic tie-breaker.
  No cache schema migration or destructive cache purge is required.

## Operational migration

1. Back up the main and cache databases and application configuration; prove the
   backups restore in an isolated environment.
2. Build a reviewed mapping with source-value checks and reject target/slug
   collisions. Rehearse both the forward update and its inverse.
3. Deploy a build with these safeguards **before** changing identifiers.
4. Quiesce writers and apply identifier changes atomically. Keep internal row IDs,
   file relationships, paths, monitoring state, and unmatched/custom records.
5. Verify application health, identifiers, counts, and relationship invariants.
   Do not use a bulk refresh as the migration mechanism or automatically search
   for/download newly discovered books as part of the verification.

Open Library work summaries commonly have no rating. A metadata profile popularity
threshold of **0** allows these records. Other filters remain independent:
`SkipMissingDate`, language, ISBN, and parts/sets rules can still exclude discovery
results. Lowering the popularity threshold does not bypass those filters.

## Regression coverage

Run the focused, offline suite:

```sh
dotnet test src/NzbDrone.Core.Test/Readarr.Core.Test.csproj -c Release \
  --filter 'FullyQualifiedName~OpenLibraryRefreshFixture|FullyQualifiedName~MusicTests.Refresh|FullyQualifiedName~CachedHttpResponseRepositoryFixture'
```

Fixtures cover pagination/fail-closed behavior, work/edition/author ID contracts,
custom IDs, missing automatic books without files, monitored legacy editions,
author mismatches/coauthors, series retention, refresh events, and duplicate-cache
reads. Provider requests are mocked; the cache repository tests use a real test
database. The metadata CI workflow includes these fixtures.
