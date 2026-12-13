# Last.fm MusicBrainz Normalizer

A local-first .NET CLI for enriching Last.fm listening history with MusicBrainz metadata, resolving recording identities, release dates and track durations, and producing reproducible listening statistics.

Status: initial specification, not yet a working normalizer.

## Goals

- Import compact Last.fm scrobble exports without changing source events.
- Resolve albums, recordings and release-specific tracks using MusicBrainz.
- Cache metadata locally and resume interrupted enrichment.
- Report nominal listening duration, coverage and unresolved matches.
- Support independent, opt-in historical correction inputs without embedding personal data or assumptions.

Read [AGENTS.md](AGENTS.md), [requirements](docs/requirements.md), [architecture](docs/architecture.md), [MusicBrainz policy](docs/musicbrainz-policy.md), and [roadmap](docs/roadmap.md) before implementation.

Only synthetic fixtures belong in this repository. Keep real exports, credentials, caches, personal historical ledgers and reports outside Git. See [data contract](docs/data-contract.md).

## Development tracking

See the [feature ledger](docs/feature-ledger.md) for ticket IDs, current statuses, dependencies and verification evidence. The roadmap remains the delivery sequence; the ledger is the manually maintained status overview.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) and [development conventions](docs/development-conventions.md). The project targets .NET 8 initially and uses TUnit for new tests. Build/test entry points and exact package versions will be verified during M1.
