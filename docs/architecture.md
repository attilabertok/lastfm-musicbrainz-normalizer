# Architecture and domain model

Initial proposal, not a mandate to create all layers immediately.

- Domain: Scrobble, SourceEventId, Artist, ReleaseGroup, Release, Recording, ReleaseTrack, PartialDate, MatchResult, DurationEvidence.
- Application: import, inventory, plan, enrich, review, aggregate; pure resolution rules separated from I/O.
- Infrastructure: JSON/ZIP reader, typed HTTP client, SQLite metadata/cache repository, clock, report writer.
- CLI: Spectre.Console.Cli parses commands and generates help. The inventory command writes JSON to standard output and usage errors to standard error. Planned commands include enrich, report and review.
- Tests: each production project has one TUnit project per test type in use, named `<ProductionProject>.Tests.<Type>`. Shared .NET and TUnit settings live in `tests/Directory.Build.props`.

MusicBrainz entities differ: recording is the audio identity; a track is a position on a particular medium of a release. A release is a specific edition, while a release group describes related editions. Store both IDs and distinguish their dates. Last.fm IDs are hints, not proof.

## Resolution flow

1. Preserve raw event and group requests by normalized comparison key and supplied IDs. A key is artist + album + title, not a globally unique title.
2. Check explicit local override and cache; flag inconsistent IDs rather than assuming they are correct.
3. Lookup release by valid album MBID and match track within its media. Prefer consistent recording ID; use title/artist/position evidence when available. Resolve multiple matching tracks only when evidence is sufficient.
4. Lookup verified recording MBID when release matching is unavailable. Use release search for missing album IDs, then recording search only as necessary.
5. Keep candidates, provenance and statuses: resolved, ambiguous, not found, invalid ID, conflicting, transient failure. Do not equate server score with probability.
6. Persist successful responses and results atomically. Cache key includes entity, identifier/query, include parameters and schema version. Store timestamps and bounded negative cache entries; transient failures are retryable, not permanent misses.
7. For reporting use verified release-track length, then verified recording length, otherwise unknown. Preserve integer milliseconds and distinguish nominal full-song time from measured listening time.

SQLite suggested tables: raw input references, artist, release_group, release, recording, release_track, lookup_cache, scrobble_mapping, user_override, run/checkpoint. Keep recording identity and context-dependent mappings separate. No SQLite dependency in domain logic.

Potential future correction module accepts caller-owned versioned adjustments and constraints (e.g. known campaign counts and earliest plausible release dates). It must not be required for ordinary metadata enrichment. No personal configuration defaults.
