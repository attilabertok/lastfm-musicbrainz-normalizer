# Feature ledger

This ledger is maintained manually. The 2026-12-14 reconciliation covered
`main` at `9ebde78`. Later changes link their verification from the relevant row. [Reconciliation evidence](#verification-on-2026-12-14)

The [roadmap](roadmap.md) defines delivery order, the [requirements](requirements.md)
define expected behavior, and this ledger tracks delivery status. IDs are stable
and are never recycled. Use LMF for features, LMB for bugs and LMT for tasks.

## Features

| Feature | Status | Specification and evidence | Notes |
| --- | --- | --- | --- |
| LMF-001: Scrobble import and validation | Complete | [R1](requirements.md#functional-requirements) · [Import tests](../tests/LastFmNormalizer.Core.Tests.Integration/ImportTests.cs) | M1. File, directory and nested ZIP imports retain source and row references. An invalid row 2 produces a diagnostic and rows 1 and 3 survive. |
| LMF-002: Entity inventory and MBID coverage | Complete | [R2](requirements.md#functional-requirements) · [Inventory tests](../tests/LastFmNormalizer.Core.Tests.Unit/InventoryTests.cs) | M1. The fixture has recording IDs on 2/3 plays and 1/2 track keys. Conflicting candidates, invalid IDs and both references for overlapping plays remain visible. |
| LMF-003: Album-first request planning | Complete | [R3, R9](requirements.md#functional-requirements) · [CLI plan tests](../tests/LastFmNormalizer.Cli.Tests.Functional/CommandTests.cs) | M2. Five plays across two track keys plan one shared release lookup. A warm checkpoint supplies the cached release. |
| LMF-004: MusicBrainz client and request safety | Complete | [API policy](musicbrainz-policy.md) · [Client and gate tests](../tests/LastFmNormalizer.Core.Tests.Integration/MusicBrainzClientTests.cs) | M2. Synthetic HTTP verifies the identifying User-Agent, shared gate, 1200 ms spacing, Retry-After, six-attempt limit and cancellation while queued. |
| LMF-005: SQLite cache, checkpoints and offline mode | Complete | [R5, R9](requirements.md#functional-requirements) · [Checkpoint tests](../tests/LastFmNormalizer.Core.Tests.Integration/EnrichmentTests.cs) | M2. Interrupted runs reuse successful lookups, failed refreshes preserve evidence, and offline replay makes zero HTTP requests. |
| LMF-006: Release lookup and track matching | Complete | [R3](requirements.md#functional-requirements) · [Track matcher tests](../tests/LastFmNormalizer.Core.Tests.Unit/TrackMatcherTests.cs) | M2. Verified tracks retain edition, recording, position and length. Conflicting IDs and ambiguous tracks retain their distinct outcomes. |
| LMF-007: Recording lookup and conservative text search | Complete | [R4](requirements.md#functional-requirements) · [Resolution tests](../tests/LastFmNormalizer.Core.Tests.Integration/RecordingResolutionTests.cs) | M3. Verified ID fallback, paginated search, offline replay and conditional dry-run requests. |
| LMF-008: Match review and manual mappings | Complete | [R4, R5, R10](requirements.md#functional-requirements) · [Manual mappings](data-contract.md#manual-mappings-json-v1) · [CLI tests](../tests/LastFmNormalizer.Cli.Tests.Functional/CommandTests.cs) | M3. Verified scoped manual assignments, row/key coverage, and candidate evidence after search expiry or interruption. |
| LMF-009: Nominal duration calculation | In progress | [R6](requirements.md#functional-requirements) · [Duration tests](../tests/LastFmNormalizer.Core.Tests.Unit/TrackMatcherTests.cs) | M4. Per-play matching prefers 240000 ms on the track over 245000 ms on the recording, falls back to the recording, and preserves unknown length. The 480000 ms sum with 2/3 duration coverage is still open. |
| LMF-010: Release dates and partial-date precision | In progress | [R7](requirements.md#functional-requirements) · [Edition date test](../tests/LastFmNormalizer.Core.Tests.Unit/TrackMatcherTests.cs) · [Roadmap](roadmap.md) | M4. Enrichment preserves a month-precision release date and a year-only release-group date. The milestone's release-date report is outstanding. |
| LMF-011: Aggregation and reproducible reports | Planned | [R8](requirements.md#functional-requirements) · [Planned outputs](data-contract.md#planned-reporting-outputs) | M4. Enrichment reports match coverage. Time-zone aware year/artist/album/track summaries, input fingerprints and aggregate duration coverage remain planned. |
| LMF-012: External historical adjustments | Planned | [R10](requirements.md#functional-requirements) · [Roadmap](roadmap.md) | M5. Optional versioned caller-owned adjustments, separate raw/adjusted reports, validation and count conservation for redistribution. No personal rules in public code. |
| LMF-013: Bulk data dump support | Deferred | [Roadmap](roadmap.md) · [API policy](musicbrainz-policy.md) | M6. Evaluate only after measured workload justifies an alternative to API/cache; no implementation commitment yet. |
| LMF-014: Live enrichment progress and CLI feedback | Planned | [R11](requirements.md#functional-requirements) · [Feature specification](features/LMF-014.md) | High-priority usability improvement for long online runs. Spectre.Console progress on stderr, truthful phase/counter updates, rate-limit and retry feedback, cancellation/resume summary; preserve JSON stdout. Independent of M4 aggregation. |
| LMF-015: Native Last.fm history importer | Planned | [R12](requirements.md#functional-requirements) · [Feature specification](features/LMF-015.md) | Optional native acquisition command in the CLI shell, backed by a dedicated Last.fm integration library. Port resumable interval/monthly exports and Input v1 JSON output. Coordinate with LMT-010 and LMF-014. |

### Verification on 2026-12-14

The following commands ran on Windows with .NET SDK 11.0.100 at `9ebde78`. Restore succeeded. The Release build finished with zero warnings and zero errors. GitHub Actions also passed the restore, build and test steps for that revision. [CI run](https://github.com/attilabertok/lastfm-musicbrainz-normalizer/actions/runs/49205746561)

```sh
dotnet restore LastFmNormalizer.sln
dotnet build LastFmNormalizer.sln --configuration Release --no-restore
dotnet test --solution LastFmNormalizer.sln --configuration Release --no-build --list-tests
dotnet test --solution LastFmNormalizer.sln --configuration Release --no-build
```

TUnit discovered 84 cases and all 84 passed offline, with zero failed and zero skipped.

| Test project | Passed |
| --- | ---: |
| LastFmNormalizer.Core.Tests.Unit | 24 |
| LastFmNormalizer.Core.Tests.Integration | 37 |
| LastFmNormalizer.Cli.Tests.Functional | 23 |

The Release CLI produced these results using the documented commands, synthetic input and a fresh cache path. [Fixture](../tests/fixtures/scrobbles.json) · [CLI usage](../README.md#run-the-inventory)

| CLI check | Observed result |
| --- | --- |
| `inventory` | Three plays, zero diagnostics, recording-ID coverage of 2/3 plays and 1/2 track keys. |
| `plan` and `enrich --offline` | One planned release lookup. Offline enrichment returned three `offlineMiss` mappings and zero HTTP requests. Both commands left the cache path absent. |
| `enrich --offline` and `review` with the [example mapping](data-contract.md#manual-mappings-json-v1) | One manually assigned play and zero HTTP requests during enrichment. Review grouped the remaining two occurrences into one item. |

## Bugs and tasks

| Item | Status | Record or evidence | Notes |
| --- | --- | --- | --- |
| LMT-001: Solution, CLI and project bootstrap | Complete | [Plan and verification](tasks/LMT-001.md) · [Build conventions](development-conventions.md#project-and-build-organization) | Verified 2026-12-14. The SLNX solution preserves all five projects and six configuration/platform combinations. All projects use central package versions, StyleCop and root build outputs. The stale-artifact check and all 84 offline tests passed. |
| LMT-002: TUnit test infrastructure and synthetic fixtures | Complete | [Test settings](../tests/Directory.Build.props) · [Fixture](../tests/fixtures/scrobbles.json) · [Nested fixture example](development-conventions.md#unit-fixture-structure-and-naming) | M1. TUnit 1.92.1 runs all three suites on Microsoft.Testing.Platform. A separate .NET 11 probe using the documented nested fixture and the same test settings discovered and passed its single case. Its restore emitted NU1900 because the NuGet audit feed was unreachable. LMT-007 tracks taxonomy. |
| LMT-003: CI build and test validation | Complete | [CI workflow](../.github/workflows/ci.yml) · [Verification](#verification-on-2026-12-14) | M1. The push workflow passed on the reviewed commit. The same restore, Release build and solution test commands passed locally. |
| LMT-004: CLI usage and milestone acceptance record | Complete | [M1 plan](superpowers/plans/2026-12-13-milestone-1.md) · [CLI usage](../README.md#run-the-inventory) · [Verification](#verification-on-2026-12-14) | M1. Import and inventory meet the R1/R2 examples. CLI tests cover usage, partial input and cancellation. The current toolchain is .NET 11 and TUnit. |
| LMT-005: Metadata workload measurement | Planned | [Roadmap](roadmap.md) · [API policy](musicbrainz-policy.md) | M6. Measure cache hits, calls, runtime and unresolved coverage on authorized local data; share only synthetic or explicitly approved non-personal evidence publicly. |
| LMT-006: Adopt Bogus and AutoFixture in existing tests | In progress | [Task and evidence](tasks/LMT-006.md) · [Test data conventions](development-conventions.md#fixtures-and-generated-data) | Seeded inventory data and injected CLI dependencies run under TUnit. LMT-001 centralized their versions. The remaining fixture audit is open. |
| LMT-007: Separate test projects by production subject and test level | In progress | [Task and project map](tasks/LMT-007.md) · [Test taxonomy](development-conventions.md#taxonomy) | Three populated projects exist. Canonical Component and Acceptance names, category metadata and verification of case preservation remain open. |
| LMT-008: StyleCop compliance and build-time code style enforcement | Planned | [Task](tasks/LMT-008.md) · [Coding conventions](development-conventions.md#coding-style-and-naming) | Remove the temporary file/rule severity downgrades introduced by LMT-001, preserve the approved global rule set, and verify build-time enforcement. |
| LMT-009: Adopt unit test naming and member-specific fixture structure | Planned | [Task](tasks/LMT-009.md) · [Unit test conventions](development-conventions.md#unit-fixture-structure-and-naming) | Audit and refactor existing unit tests to the partial outer fixture and derived nested member groups; preserve TUnit discovery and behavior. Coordinate with LMT-007 and LMT-006. |
| LMT-010: Separate external service integrations from Core and CLI | Planned | [Task](tasks/LMT-010.md) · [Target architecture](architecture.md#planned-service-integration-boundaries) | Extract the existing MusicBrainz transport, wire DTOs and provider-specific request policy into a library; establish the matching Last.fm integration boundary. Keep one executable CLI composition root, preserve cache compatibility and existing offline behavior. |
| LMB-001: MusicBrainz HTTP redirects abort online enrichment | Open | [Bug report](bugs/LMB-001.md) | Blocking real online enrichment. HTTP 301 becomes a global request failure; investigate Location and support verified MBID redirects through the shared request gate, preserving cache and original hints. Prioritize before further bulk online runs. |
| LMB-002: Track MBID hints incorrectly restricted to recording IDs | Open | [Bug report](bugs/LMB-002.md) | Confirmed live-data mismatch with release-track IDs; support both typed identities, preserve conservative matching, investigate remaining conflicts and recompute stale cached decisions without refetching metadata. Coordinate with LMB-001; high priority for M4. |

Add each reported bug to this section using a new LMB ID and link its dedicated record.

M4 is the next delivery milestone and covers duration, release dates and aggregate reports (LMF-009–011). Prioritize LMF-014 alongside or before M4 to support long-running cache-building runs. LMF-015 is independent of M4–M5; deliver the integration boundary in LMT-010 before or alongside the importer. M5 covers historical adjustments. M6 starts with workload measurement before any decision on bulk data. For maintenance, classify the tests (LMT-007) before refactoring their fixture structure (LMT-009) and data setup (LMT-006). Coordinate those slices with StyleCop cleanup (LMT-008) so moved files are not left with obsolete diagnostic exceptions.

## Statuses

- **Planned:** a plan exists; implementation has not been confirmed.
- **In progress:** implementation is underway.
- **Blocked:** work cannot continue until the noted blocker is resolved.
- **Complete:** implementation and its acceptance checks have been verified.
- **Deferred:** intentionally postponed.
- **Open:** a reported bug or requested task has not been verified complete;
  it may still need triage or a plan.
- **Status unverified:** a document or implementation exists, but its
  implementation/acceptance state has not been established.

Update the status and review date when work starts, blocks or completes; link
to the relevant plan, issue or evidence. Mark Complete only after actual
acceptance checks pass, and record the verification commands/results or link
to them. Do not mark unrelated work complete or infer completion from a
commit, code presence or CI alone. Keep detailed checklists in the plan or
issue rather than duplicating them here.

For larger items use linked design/plan documents; for individual bugs and
tasks use `docs/bugs/LMB-xxx.md` and `docs/tasks/LMT-xxx.md` as needed.
Record blockers explicitly, preserve unrelated entries and keep completed IDs
for traceability. Keep personal data and personal historical research in the
private workspace; this public ledger tracks reusable software only.
