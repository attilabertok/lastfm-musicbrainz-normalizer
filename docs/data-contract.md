# Input and output contract

## Input v1

UTF-8 JSON array of events. Each object contains timestamp (Unix seconds UTC), artist, track, album, artistMbid, trackMbid, albumMbid. IDs may be null or empty. Album may be empty; retain original values. Treat trackMbid as a candidate recording ID and albumMbid as a candidate release ID until verified. A valid UUID is not evidence that the resource exists.

See [synthetic example](../tests/fixtures/scrobbles.json). No real user names or real listening logs in this repository. Input may be a single file, folder or ZIP; never extract unsafe archive paths. Enumerate entries deterministically. Record provenance (source file/entry and row). Time-zone conversion is for aggregation, not source mutation.

## Output v1 proposal

- Inventory JSON: source counts, row coverage, distinct raw comparison keys, GUID counts, missing and conflicting IDs.
- Enriched mapping JSONL or CSV: source event reference, raw artist/album/track, canonical IDs, match status/evidence, candidate references, durationMs nullable, durationSource, releaseDate and firstReleaseDate (partial strings), lookup provenance.
- Run summary: schema version, tool version, input fingerprints, configuration, request counts, cache hits, failures, timestamps.
- Aggregates: raw count, known duration sum (ms), unknown count, coverage numerator/denominator, optional adjusted count clearly labeled. No implicit imputation.

An external correction input contract is a future milestone. It must include its version, provenance, scope and explicit adjustment rules, and be validated before any adjusted output is generated.
