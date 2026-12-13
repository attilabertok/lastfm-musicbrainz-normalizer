# Last.fm MusicBrainz Normalizer

A local-first .NET CLI for enriching Last.fm listening history with MusicBrainz metadata, resolving recording identities, release dates and track durations, and producing reproducible listening statistics.

Milestone 1 provides offline scrobble import and a JSON inventory of the MusicBrainz IDs supplied in an export. Metadata enrichment and listening-duration reports are planned.

## Run the inventory

Install the .NET 11 SDK, then run these commands from the repository root.

```sh
dotnet build LastFmNormalizer.sln
dotnet test --solution LastFmNormalizer.sln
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

## Run a test project

The solution runs all three TUnit projects. To run one suite, use its directory under `tests/`, for example `dotnet test --project tests/LastFmNormalizer.Core.Tests.Unit`.

| Project | Coverage |
|---|---|
| `LastFmNormalizer.Core.Tests.Unit` | In-memory inventory rules, MBID coverage, conflicts and duplicates |
| `LastFmNormalizer.Core.Tests.Integration` | File, directory and ZIP imports, diagnostics and fixture-based inventory |
| `LastFmNormalizer.Cli.Tests.Functional` | In-process command parsing, help, JSON output, exit codes and cancellation |

## Goals

- Import compact Last.fm scrobble exports without changing source events.
- Resolve albums, recordings and release-specific tracks using MusicBrainz.
- Cache metadata locally and resume interrupted enrichment.
- Report nominal listening duration, coverage and unresolved matches.
- Support independent, opt-in historical correction inputs without embedding personal data or assumptions.

Read [AGENTS.md](AGENTS.md), [requirements](docs/requirements.md), [architecture](docs/architecture.md), [MusicBrainz policy](docs/musicbrainz-policy.md), and [roadmap](docs/roadmap.md) before implementation.

Only synthetic fixtures belong in this repository. Keep real exports, credentials, caches, personal historical ledgers and reports outside Git. See [data contract](docs/data-contract.md).
