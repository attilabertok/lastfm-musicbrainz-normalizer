# Requirements and specification by example

## Scope

Build an offline-capable CLI for metadata enrichment, then duration-weighted analysis. Historical repair is a separate opt-in input or extension; the normalizer must never automatically delete or backdate plays. Initially support existing compact JSON exports; optional native acquisition is planned under R12. Existing exports remain first-class inputs without Last.fm credentials or network access.

## Functional requirements

| ID | Behavior |
|---|---|
| R1 | Import a file, directory of exports or ZIP; validate schema, preserve raw strings, timestamps, optional MBIDs and source provenance. Report invalid rows; never discard silently. |
| R2 | Produce inventory of scrobble occurrences, distinct artist/album/title keys, distinct valid GUIDs, conflicts and missing IDs. Distinguish row vs unique-entity coverage. |
| R3 | Plan album-first requests and deduplicate exact lookups across files/runs. Validate entity type, artist, album and track evidence. |
| R4 | Resolve remaining recordings by ID, then conservative text search; ambiguous or conflicting matches are reviewable, not silently accepted. |
| R5 | Persist metadata, lookup status, evidence, user overrides and checkpoints locally. Resume without repeating successful work. |
| R6 | Compute nominal listening duration using release track length when verified, otherwise verified recording length; exclude unresolved lengths from known sum and report coverage. |
| R7 | Preserve release-specific and release-group earliest dates with precision; do not infer actual listening date from release date. |
| R8 | Export machine-readable reports with inputs, version, settings, counts, errors, match and duration coverage; group by configured time zone/year, artist, album or track. |
| R9 | Support offline/cache-only run and dry-run request planning. Report unresolved data without contacting service in offline mode. |
| R10 | Support optional external mappings/adjustments through documented versioned contracts. Raw and adjusted statistics stay separate; adjustments are auditable. |
| R11 | Provide timely, truthful progress and status feedback during long-running enrichment, including cache hits, network requests, retry/backoff, resolution phases and cancellation. Keep machine-readable stdout and exit codes compatible; provide a quiet mode and non-interactive fallback. |
| R12 | Optionally download a user-specified Last.fm history interval using a native importer, with monthly partitioning, resumable pagination, safe credential handling and atomic Input v1 JSON exports. Report incomplete/inconsistent acquisition; keep acquisition and MusicBrainz enrichment independent. |

## Nonfunctional requirements

- One in-flight MusicBrainz request, at least 1.2 seconds between starts, including retries. Honor server backoff.
- Graceful cancellation, durable progress and bounded retries; no endless loops.
- Default tests offline, no credentials required for MusicBrainz public metadata.
- Local personal data stays out of Git and logs; send only necessary metadata to MusicBrainz. Use invariant serialization and explicit time zone.

## Acceptance examples across milestones

Milestone 1 covers import and inventory (R1 and R2). Milestone 2 covers release planning and matching (R3) with checkpoints and offline replay. Milestone 3 adds recording lookup and search (R4), reviewable evidence and dry-run fallback planning (R5 and R9), and versioned manual mappings (the identity-mapping portion of R10). Duration aggregation and historical adjustments follow the [roadmap](roadmap.md).

| Given | When | Then |
|---|---|---|
| The three plays in the synthetic fixture | Inventory candidate recording IDs | Two of three plays and one of two track keys have a valid ID |
| A schema-invalid row between two valid plays | Import | Report the source and row 2, retain rows 1 and 3 |
| One track key observed with two valid recording IDs | Inventory | List both candidate IDs and count one conflicting key |
| Three plays of one track, two of another, same release ID | Plan requests | Five raw events, two track keys, one release request |
| Release track has 240000 ms; same recording has 245000 ms | Resolve verified track | Use 240000 ms, record source as release track |
| Two plays of a 240000 ms track, one unknown | Aggregate | 480000 ms known, coverage 2/3; unknown is not a zero-duration play |
| Two releases with identical titles and incompatible artist IDs | Resolve | Conflict remains unresolved pending review |
| The cached search for those releases is 25 hours old | Review offline | Retain both candidates and their original retrieval time, and flag the lookup as stale |
| Two plays share a recording ID and album title, without a release ID | Plan with a cold cache | Show one recording lookup followed by conditional release and recording searches |
| Cached release response and interrupted previous run | Resume | No new request for that successful cached response |
| 503 then success | Retry | Shared gate and backoff apply; retry count is bounded |
| 404, malformed GUID, or missing length | Enrich | Distinct diagnostic outcomes; no fabricated metadata |
| A year-only release date | Import metadata | Preserve year precision; do not invent January 1 |
| A track title differs by case, or contains a meaningful live/remix suffix | Match | Normalize comparison conservatively, preserve original; never erase version distinction |
| Two identical events in overlapping exports | Import | Report potential duplicate; no automatic deletion without explicit policy |
