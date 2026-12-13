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

## Planned enrichment and reporting outputs

- Enriched mapping JSONL or CSV: source event reference, raw artist/album/track, canonical IDs, match status/evidence, candidate references, durationMs nullable, durationSource, releaseDate and firstReleaseDate (partial strings), lookup provenance.
- Run summary: schema version, tool version, input fingerprints, configuration, request counts, cache hits, failures, timestamps.
- Aggregates: raw count, known duration sum (ms), unknown count, coverage numerator/denominator, optional adjusted count clearly labeled. No implicit imputation.

An external correction input contract is a future milestone. It must include its version, provenance, scope and explicit adjustment rules, and be validated before any adjusted output is generated.
