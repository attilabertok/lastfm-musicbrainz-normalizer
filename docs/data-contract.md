# Input and output contract

## Input v1

Each UTF-8 JSON export is an array of objects. Field names are case-sensitive. `timestamp` is an integer Unix timestamp in seconds UTC within the .NET `DateTimeOffset` range. `artist` and `track` are nonblank strings. `album` is a required string and may be empty. The optional strings `artistMbid`, `trackMbid` and `albumMbid` may be absent, null or empty. Repeating a contract field makes that row ambiguous and produces a diagnostic. The importer retains the supplied strings and timestamp on each accepted event.

A directory contributes its top-level `.json` files. A ZIP contributes `.json` entries at every depth, read directly from the archive. Extension matching ignores case and sources are ordered by ordinal name. Rows are numbered from 1 within each file or entry. ZIP source references include the archive and entry, such as `exports.zip!/part/a.json`. If an entry name repeats, its occurrences are numbered in archive order as `exports.zip!1/part/a.json`, `exports.zip!2/part/a.json`. See the [synthetic export](../tests/fixtures/scrobbles.json).

## Inventory JSON v1

The report contains `schemaVersion`, `sources`, `diagnostics` and `inventory`. Each source has accepted and invalid row counts. Schema errors identify the source and row. Malformed JSON or an unreadable source has a source-level diagnostic with a null row number. Processing continues with the next source. An empty array contributes zero plays. A directory or ZIP with no JSON exports produces a diagnostic.

The inventory counts every accepted occurrence. It lists comparison keys for artists, artist–album pairs and artist–album–track triples. Comparison trims outer whitespace and uppercases invariantly. Internal spacing, punctuation, version suffixes and an empty album component remain significant. A key groups observations for inspection. Identity resolution requires additional evidence.

| Field per entity kind | Counting rule |
|---|---|
| `rows` | `withValidMbid / total` measures coverage across accepted plays. Missing includes absent, null or blank IDs. Invalid includes other strings that fail the candidate-ID check. |
| `keys` | `withValidMbid / total` counts distinct comparison keys with at least one valid candidate. `conflicting` counts the subset with multiple distinct candidates. Empty input yields 0/0. |
| `entries` | Each key lists its play count and all distinct candidate MBIDs. |
| `distinctValidMbids`, `invalidIds` | The distinct GUID count spans all keys of that kind. Invalid-ID references identify the original source and row. |

Candidate MBIDs use hyphenated GUID syntax (case-insensitive, surrounding whitespace ignored). The all-zero GUID is invalid. Track IDs are candidate recording IDs and album IDs are candidate release IDs. MusicBrainz verification belongs to enrichment.

`potentialDuplicates` groups source and row references whose timestamp and all six imported strings are equal. Every occurrence contributes to the inventory. Missing and explicitly null optional fields both import as null. Case and whitespace differences remain distinct when identifying duplicates.

## Plan and enrichment JSON v2

`plan` and `enrich` include `schemaVersion`, `sources` and import `diagnostics` as in the inventory. Counts include every accepted row, including repeated plays.

| Plan field | Meaning |
|---|---|
| `plan.occurrences`, `plan.trackKeys` | Accepted plays and distinct artist–album–track comparison keys across the input. |
| `plan.releases` | One entry per eligible release MBID in GUID order. The action is `lookup` for a cold or expired entry, or `useCache` with its cached status. |
| `plan.requests` | One entry per known request path, in resolution order. Fields are `request`, `entity` (release, recording or their search), nullable `entityId`, `action`, nullable `cachedStatus` and `conditional`. |
| `plan.skipped` | Source, row and issue for plays with malformed hints, conflicting IDs or explicit manual assignments. A missing release ID starts fallback planning. |

Planning replays resolution with the current cache. An entry is conditional when every play that might use it must first receive an unknown response. A search may discover more pages or a candidate ID to verify. Those paths appear once the preceding responses are available. For example, a play with only a recording MBID and an album title starts with a recording lookup, followed by conditional release and recording searches.

An enrichment report contains the `mode`, total `httpRequests` including retries, distinct `lookups`, `coverage`, and one mapping per accepted play in import order. Each mapping includes the original `event`, supplied planned `releaseId` if any, `match`, and ordered request paths. Join `mappings[].requests[]` to `lookups[].request` for the entity, status, origin (`network`, `cache`, or `none`), attempts, retrieval time and evidence. When fallback follows a release lookup, `priorMatch` retains that release result.

The planner checks every supplied MBID and flags contradictory candidates for the same inventory key across all input files. Each eligible event uses its own release ID. A match requires the returned release ID, album title, release-track title and artist credit to agree. Artist and recording IDs further constrain the match when supplied. Text comparison follows the inventory rules. Matching includes all media, pregaps and data tracks. The track artist credit takes precedence over the recording credit. A complete credited or canonical artist name includes its join phrases.

| Match status | Meaning |
|---|---|
| `resolved` | A verified release track fills `verified` with edition, IDs, positions, dates and duration. A recording-only match fills `recording` with its ID and duration evidence and leaves `verified` null. |
| `manual` | `manual` contains the explicit assignment, scope and reason. Duration and dates remain unknown. |
| `ambiguous`, `conflicting`, `insufficientEvidence` | Multiple compatible tracks, contradictory evidence, or missing evidence required to verify the track. Available track candidates include their IDs and positions. |
| `notFound` | An HTTP 404, a missing track on a release or a completed search with no matching candidate. The lookup and match evidence identify the case. |
| `invalidId`, `missingReleaseId` | A supplied MBID is malformed or the play lacks a release ID for this lookup. |
| `offlineMiss` | Offline mode found no current cache entry. |
| `transientFailure`, `requestFailed`, `invalidResponse` | Retry budget exhausted, a non-retryable HTTP response, or an unusable response body or identity. |
| `deferred` | An earlier service failure stopped new network requests in this run. |

Only a resolved match has a `verified` value. Its `durationMs` takes the release-track length first and the recording length second, with `durationSource` set to `releaseTrack` or `recording`. A missing length yields null and `unknown`. These are nominal lengths in integer milliseconds. `releaseDate` and the release group's optional `firstReleaseDate` preserve the precision supplied by MusicBrainz.

Recording fallback verifies the supplied ID, title and artist credit. For a missing album ID, release search can identify an edition which is then checked against its media. Recording search verifies its candidate by ID and checks any supplied album context. Search compares exact normalized titles and artist credits across pages. Multiple plausible candidates, incompatible artist identities or an incomplete result set require review. `entityCandidates` carries IDs, credit and the search score when supplied.

`coverage.rows` counts plays. `coverage.trackKeys` counts distinct artist–album–track keys. Both contain `total`, `verified`, `manual`, `unresolved`, `conflicting` and `ambiguous`. Conflicting and ambiguous counts are subsets of unresolved. A key counts as assigned when all its plays are assigned to one recording. If any contributing assignment is manual, that key counts as manual. `identityConflicts` lists keys with multiple assigned recording IDs.

## Review JSON v1

`review` emits `sources`, `diagnostics`, `coverage`, `lookups` and `items`. Items group unresolved plays by scope and include assigned plays when their key has conflicting recording identities. Each item carries the match, any prior match, request paths and source/row references. Review reads the latest stored responses, even after expiry. Each expired lookup has `isStale: true` and retains its `retrievedAt` timestamp. Planning and ordinary enrichment use current cache entries.

## Manual mappings JSON v1

Pass a UTF-8 JSON file to `--mappings` on `plan`, `enrich` or `review`. This example applies to one track in the synthetic fixture.

```json
{
  "schemaVersion": 1,
  "mappings": [{
    "scope": {
      "artist": "Synthetic Ensemble",
      "album": "Example Suite",
      "track": "Second Movement",
      "albumMbid": "33333333-3333-4333-8333-333333333333"
    },
    "recordingId": "99999999-9999-4999-8999-999999999999",
    "reason": "Synthetic example based on the edition booklet."
  }]
}
```

The scope requires artist, album (which may be empty) and track. Optional `artistMbid`, `albumMbid` and `trackMbid` match the source hints. Omitted, null or blank hints match absent hints only. Names use the inventory comparison rules. Valid hint IDs compare in canonical form. Each assignment requires a nonempty recording GUID and a nonblank reason. Supply `releaseId` and `trackId` together to identify an edition track. Duplicate normalized scopes, unknown fields, invalid assignments and unsupported versions produce an error. Reuse the file on subsequent runs to apply the same decisions.

## Planned reporting outputs

- Enriched mapping JSONL or CSV: source event reference, raw artist/album/track, canonical IDs, match status/evidence, candidate references, durationMs nullable, durationSource, releaseDate and firstReleaseDate (partial strings), lookup provenance.
- Run summary: schema version, tool version, input fingerprints, configuration, request counts, cache hits, failures, timestamps.
- Aggregates: raw count, known duration sum (ms), unknown count, coverage numerator/denominator, optional adjusted count clearly labeled. No implicit imputation.

An external correction input contract is a future milestone. It must include its version, provenance, scope and explicit adjustment rules, and be validated before any adjusted output is generated.
