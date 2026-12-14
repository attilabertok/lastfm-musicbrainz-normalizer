# Architecture and domain model

Initial proposal, not a mandate to create all layers immediately.

- Domain: Scrobble, SourceEventId, Artist, ReleaseGroup, Release, Recording, ReleaseTrack, PartialDate, MatchResult, DurationEvidence.
- Application: import, inventory, plan, enrich, review, aggregate; pure resolution rules separated from I/O.
- Infrastructure: JSON/ZIP reader, typed HTTP client, SQLite metadata/cache repository, clock, report writer.
- Spectre.Console.Cli parses `inventory`, `plan`, `enrich` and `review`. Commands write JSON to standard output and usage errors to standard error.
- Each production project has one TUnit project per test type in use, named `<ProductionProject>.Tests.<Type>`. Integration tests isolate SQLite and HTTP. The root `Directory.Build.props` supplies shared .NET and analyzer settings. `tests/Directory.Build.props` imports it and adds TUnit.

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

The release lookup implementation uses `lookup_cache` as its per-release checkpoint. The request key includes the schema version, entity, MBID, include parameters and format. The row holds the retrieval time and validated JSON response, or a bounded HTTP 404. `track_match` stores the decision and evidence per response revision, comparison key and artist/recording hints. Refresh replaces the response and dependent mappings in one SQLite transaction. A failed refresh preserves the previous checkpoint. Later exports can add track contexts using the cached response.

The typed HTTP client uses one process-wide request gate. It serializes attempts, spaces starts by at least 1200 ms and applies service cooldowns to every caller. Transient errors get at most six attempts, with exponential backoff starting at five seconds, jitter, and any longer Retry-After interval. The CLI stops new requests after exhausted retries or a non-retryable HTTP error. Offline runs and planning open the cache read-only. Cross-process rate coordination is outside the gate's scope.

Recording lookups and individual search pages share the same request gate and SQLite checkpoint format as release lookups. Search reads at most five pages of up to 25 hits each. The matcher retains candidates for review when pagination is incomplete, names have incompatible artist identities or several candidates remain plausible. Each selected search candidate requires an ID lookup before assignment.

Planning replays the resolver against current cache entries. Once a play needs an uncached response, its later known steps are conditional. Review replays the same resolver read-only against the most recent stored responses, retaining their timestamps and flagging expired entries. A versioned local mappings file can override an exact scope before requests are scheduled. See the [data contract](data-contract.md#manual-mappings-json-v1).

Potential future correction module accepts caller-owned versioned adjustments and constraints (e.g. known campaign counts and earliest plausible release dates). It must not be required for ordinary metadata enrichment. No personal configuration defaults.

## Planned service integration boundaries

The target structure for LMT-010 and LMF-015 is a single executable shell
and two separate external-service data-access libraries:

```text
LastFmNormalizer.Cli              executable / composition root
  -> LastFmNormalizer.Core        application/domain rules and ports
  -> LastFmNormalizer.LastFm      Last.fm acquisition adapter
  -> LastFmNormalizer.MusicBrainz MusicBrainz metadata adapter

LastFmNormalizer.LastFm      -> Core (contracts/ports)
LastFmNormalizer.MusicBrainz -> Core (contracts/ports)
Core                         -> neither concrete service adapter
```

CLI owns command parsing, presentation, credentials/configuration wiring and
composition. Core owns provider-independent scrobble data, acquisition
orchestration, identity/matching rules, enrichment and reporting use cases,
and the contracts they require. LastFm owns Last.fm HTTP, wire DTOs,
pagination protocol, rate/retry policy and mapping to the input contract.
MusicBrainz owns MusicBrainz HTTP, wire DTOs, provider-specific requests,
response validation and rate/retry policy. Do not have the service adapters
reference one another. Prefer small explicit contracts over a generic
provider framework.

Persist raw Last.fm history as the existing Input v1 JSON files. Keep
page checkpoints separate from the importable files. Preserve the existing
MusicBrainz SQLite cache schema and request keys during the refactor.
Keep storage behind the appropriate ports; provider-specific cache I/O may
live in its adapter, while shared/local file and persistence adapters can be
split into a separate library only if a real dependency boundary warrants it.
Keep matching and report rules independent of HTTP and SQLite. No duplicate
executables or dependency cycles.

The CLI will add an explicit `import-lastfm` command, independent of
`inventory`, `plan`, `enrich` and `review`. Existing local export consumers
must work without Last.fm credentials and neither provider may be contacted
implicitly by the other. Progress presentation stays in CLI, with typed
events/contracts from the use cases and adapters as needed.

See [LMT-010](tasks/LMT-010.md) and [LMF-015](features/LMF-015.md).
This is a target architecture, not a claim that the extraction is complete.
