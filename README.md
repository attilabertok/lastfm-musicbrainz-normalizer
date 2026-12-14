# Last.fm MusicBrainz Normalizer

A local-first .NET CLI for enriching Last.fm listening history with MusicBrainz metadata, resolving recording identities, release dates and track durations, and producing reproducible listening statistics.

The CLI imports scrobbles, inventories their supplied IDs and matches plays to MusicBrainz release tracks or recordings. A local SQLite cache supports dry-run planning, offline enrichment, review and interrupted runs.

## Run the inventory

Install the .NET 11 SDK, then run these commands from the repository root.

```sh
dotnet restore LastFmNormalizer.slnx
dotnet build LastFmNormalizer.slnx --no-restore
dotnet test --solution LastFmNormalizer.slnx
dotnet run --project src/LastFmNormalizer.Cli -- inventory --help
dotnet run --project src/LastFmNormalizer.Cli -- inventory tests/fixtures/scrobbles.json
```

Replace the fixture path with a UTF-8 JSON file, a directory containing JSON exports, or a ZIP archive. The command writes JSON to standard output. To save an inventory, redirect it to a local file outside your input directory.

The fixture contains three plays from one artist and album. Two plays have a candidate recording MBID. Both use the same track key, giving recording-ID coverage of **2/3 plays** and **1/2 track keys**.

| Exit code | Meaning |
|---|---|
| 0 | All sources and rows imported. The report can still contain missing, invalid or conflicting IDs. |
| 1 | Import diagnostics are present. Read `diagnostics` and use the accepted-row counts to interpret the partial inventory. |
| 2 | Invalid command or arguments. Usage is written to standard error. |
| 130 | Import or inventory was cancelled. |

## Plan and enrich

Use `plan` for a dry run and `enrich --offline` to match plays using only the local cache. Both accept the same input formats as `inventory`, emit JSON on stdout and can read an existing cache without creating one.

```sh
dotnet run --project src/LastFmNormalizer.Cli -- plan tests/fixtures/scrobbles.json --cache cache/releases.db
dotnet run --project src/LastFmNormalizer.Cli -- enrich tests/fixtures/scrobbles.json --cache cache/releases.db --offline
```

With an empty cache, the fixture plans one shared release lookup for three plays and two track keys. In `plan.requests`, later recording lookups and searches have `conditional: true` when an earlier response could resolve the play. Offline enrichment reports three `offlineMiss` mappings and zero HTTP requests.

To enrich your own export online, run the following command. ID lookups send release or recording MBIDs. Fallback searches send the artist and relevant album or track names. Export rows and timestamps stay local.

```sh
dotnet run --project src/LastFmNormalizer.Cli -- enrich path/to/export.json --cache cache/releases.db
```

After Ctrl+C, repeat the command with the same cache to resume. Successful ID lookups remain current until an explicit `--refresh`. Search pages and HTTP 404s remain current for 24 hours. The default cache is `LastFmNormalizer/cache.db` under the current user's local application-data directory. Use one online process per public IP.

An enrichment report with unresolved tracks or offline misses exits 0. Import diagnostics, service failures or local I/O errors give exit 1. Usage errors give exit 2 and cancellation gives exit 130. The [data contract](docs/data-contract.md) describes the statuses, evidence and duration fields.

## Review unresolved plays

`review` reads the last cached evidence, including older search results. Each item lists its candidates, the occurrences it affects and a `scope` you can copy into a local mappings file. Lookups include the retrieval time and mark expired evidence with `isStale`.

```sh
dotnet run --project src/LastFmNormalizer.Cli -- review tests/fixtures/scrobbles.json --cache cache/releases.db
dotnet run --project src/LastFmNormalizer.Cli -- enrich tests/fixtures/scrobbles.json --offline --cache cache/releases.db --mappings private/mappings.json
```

For the second command, save the [synthetic mappings example](docs/data-contract.md#manual-mappings-json-v1) as `private/mappings.json`. It assigns the fixture's Second Movement to a recording. The enrichment report counts that play under `coverage.rows.manual` and preserves the original event. Run `review` again with the same `--mappings` option to see the remaining items. Keep your mappings file outside the export directory.

## Run a test project

The solution runs all three TUnit projects. To run one suite, use its directory under `tests/`, for example `dotnet test --project tests/LastFmNormalizer.Core.Tests.Unit`.

| Project | Coverage |
|---|---|
| `LastFmNormalizer.Core.Tests.Unit` | Inventory, plan conflicts, track matching, duration sources and edition dates |
| `LastFmNormalizer.Core.Tests.Integration` | Imports, synthetic HTTP, shared request gate, retries, SQLite checkpoints, offline replay and refresh |
| `LastFmNormalizer.Cli.Tests.Functional` | In-process command parsing, help, JSON output, exit codes and cancellation |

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

See [CONTRIBUTING.md](CONTRIBUTING.md) and [development conventions](docs/development-conventions.md). The project targets .NET 11 and uses TUnit.

Edit direct package versions in `Directory.Packages.props`. The shared build writes assemblies under `bin/<ProjectName>/<Configuration>/net11.0` and intermediates under `obj/<ProjectName>` at the repository root. After restore, run `dotnet msbuild eng/verify-build.proj` to build Release with stale source files in the former project-local output directories and verify the paths for every project.
